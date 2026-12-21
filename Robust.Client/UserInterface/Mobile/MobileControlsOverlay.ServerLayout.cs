using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Robust.Client.UserInterface.Mobile;

public sealed partial class MobileControlsOverlay
{
    private const string ServerLayoutsFileName = "mobile_server_layouts.json";
    private const int MaxServerControls = 32;

    private static readonly HashSet<string> ProtectedButtonIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "edit",
        "hide",
        "esc",
        "keyb",
        "more"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly PanelContainer _serverPromptPanel = new() { Visible = false };
    private readonly Label _serverPromptTitle = new()
    {
        Text = "SERVER CUSTOM CONTROLS",
        FontColorOverride = new Color(255, 215, 0),
        HorizontalAlignment = HAlignment.Center
    };
    private readonly Label _serverPromptDesc = new()
    {
        Text = string.Empty,
        HorizontalAlignment = HAlignment.Center
    };

    private readonly Dictionary<string, Vector2> _pendingNormalizedPositions = new(StringComparer.OrdinalIgnoreCase);

    private string? _currentServerKey;
    private bool _usingServerLayout;
    private string _activeServerLayoutHash = string.Empty;
    private ServerLayoutPreset? _activeServerPreset;
    private ServerLayoutPreset? _pendingServerPreset;
    private string _pendingServerHash = string.Empty;
    private bool _serverLayoutChecked;

    private sealed class ServerLayoutRecord
    {
        public string Decision { get; set; } = string.Empty;
        public string ServerLayoutHash { get; set; } = string.Empty;
        public string? SerializedLayout { get; set; }
    }

    private sealed class ServerControlEntry
    {
        public string Id { get; set; } = string.Empty;
        public string? Label { get; set; }
        public string? Key { get; set; }
        public string? Special { get; set; }
        public float? X { get; set; }
        public float? Y { get; set; }
        public float? Size { get; set; }
        public string? Accent { get; set; }
        public bool? Toggle { get; set; }
    }

    private sealed class ServerLayoutPreset
    {
        public string? Name { get; set; }
        public bool ReplaceDefaults { get; set; }
        public List<ServerControlEntry> Controls { get; set; } = new();
        public List<string> Hide { get; set; } = new();
    }

    private void InitializeServerLayoutPrompt()
    {
        _serverPromptPanel.PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = new Color(18, 22, 32, 248),
            BorderColor = new Color(255, 215, 0, 240),
            BorderThickness = new Thickness(2)
        };
        _modalOverlay.AddChild(_serverPromptPanel);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            Margin = new Thickness(16, 14)
        };
        _serverPromptPanel.AddChild(root);

        root.AddChild(_serverPromptTitle);
        root.AddChild(_serverPromptDesc);

        var note = new Label
        {
            Text = "Applies only to this server. Your global layout stays untouched.",
            FontColorOverride = new Color(185, 195, 210),
            HorizontalAlignment = HAlignment.Center
        };
        root.AddChild(note);

        var btnRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 12,
            HorizontalAlignment = HAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0)
        };
        root.AddChild(btnRow);

        var declineBtn = new Button { Text = "DECLINE (KEEP MINE)", MinSize = new Vector2(170, 40) };
        declineBtn.OnPressed += _ => DeclinePendingServerLayout();
        btnRow.AddChild(declineBtn);

        var acceptBtn = new Button { Text = "ACCEPT LAYOUT", MinSize = new Vector2(170, 40) };
        acceptBtn.OnPressed += _ => AcceptPendingServerLayout();
        btnRow.AddChild(acceptBtn);

        _client.RunLevelChanged += OnClientRunLevelChanged;
        if (_client.RunLevel == ClientRunLevel.InGame)
        {
            EvaluateServerMobileLayout();
        }
    }

    private void OnClientRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel == ClientRunLevel.Initialize)
        {
            _serverLayoutChecked = false;
            return;
        }

        if (args.NewLevel == ClientRunLevel.InGame)
        {
            EvaluateServerMobileLayout();
        }
    }

    private void EvaluateServerMobileLayout()
    {
        if (_serverLayoutChecked)
            return;
        _serverLayoutChecked = true;

        if (!TryLoadServerLayoutJson(out var rawJson))
            return;

        if (!TryParseServerLayoutPreset(rawJson, out var preset, out var hash))
            return;

        _currentServerKey = ResolveServerKey();
        var store = LoadServerLayoutsStore();
        if (store.TryGetValue(_currentServerKey, out var record) &&
            string.Equals(record.ServerLayoutHash, hash, StringComparison.Ordinal))
        {
            if (string.Equals(record.Decision, "accepted", StringComparison.Ordinal))
            {
                _activeServerPreset = preset;
                _activeServerLayoutHash = hash;
                _usingServerLayout = true;
                UpdateServerLayoutBanner();

                if (!string.IsNullOrEmpty(record.SerializedLayout))
                {
                    RestoreDefaultButtons();
                    ApplySerializedLayout(record.SerializedLayout);
                    InvalidateArrange();
                }
                else
                {
                    ApplyServerPreset(preset, hash);
                }
            }
            return;
        }

        ShowServerLayoutPrompt(preset, hash);
    }

    private string ResolveServerKey()
    {
        if (AppDomain.CurrentDomain.GetData("SS14_SERVER_KEY") is string key && !string.IsNullOrWhiteSpace(key))
            return key.Trim().ToLowerInvariant();

        var name = _client.GameInfo?.ServerName;
        return !string.IsNullOrWhiteSpace(name) ? name.Trim().ToLowerInvariant() : "default";
    }

    private bool TryLoadServerLayoutJson(out string rawJson)
    {
        rawJson = string.Empty;
        try
        {
            if (_res.TryContentFileRead(new ResPath("/mobile_layout.json"), out var stream))
            {
                using (stream)
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    rawJson = reader.ReadToEnd();
                    if (!string.IsNullOrWhiteSpace(rawJson))
                        return true;
                }
            }
        }
        catch { }

        if (AppDomain.CurrentDomain.GetData("SS14_SERVER_MOBILE_LAYOUT") is string infoJson &&
            !string.IsNullOrWhiteSpace(infoJson))
        {
            rawJson = infoJson;
            return true;
        }

        return false;
    }

    private static bool TryParseServerLayoutPreset(string rawJson, out ServerLayoutPreset preset, out string hash)
    {
        preset = new ServerLayoutPreset();
        hash = string.Empty;

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return false;

            if (root.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
                preset.Name = nameEl.GetString();

            if (root.TryGetProperty("replace_defaults", out var repEl) &&
                (repEl.ValueKind == JsonValueKind.True || repEl.ValueKind == JsonValueKind.False))
            {
                preset.ReplaceDefaults = repEl.GetBoolean();
            }

            if (root.TryGetProperty("hide", out var hideEl) && hideEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in hideEl.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        var id = item.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(id) && !ProtectedButtonIds.Contains(id))
                            preset.Hide.Add(id);
                    }
                }
            }

            if (root.TryGetProperty("controls", out var ctrlsEl) && ctrlsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in ctrlsEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                        continue;
                    if (preset.Controls.Count >= MaxServerControls)
                        break;

                    var id = item.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                        ? idEl.GetString()?.Trim()
                        : null;
                    if (string.IsNullOrEmpty(id) || ProtectedButtonIds.Contains(id))
                        continue;

                    var entry = new ServerControlEntry
                    {
                        Id = SanitizeToken(id),
                        Label = item.TryGetProperty("label", out var lEl) && lEl.ValueKind == JsonValueKind.String
                            ? SanitizeToken(lEl.GetString() ?? "")
                            : null,
                        Key = item.TryGetProperty("key", out var kEl) && kEl.ValueKind == JsonValueKind.String
                            ? kEl.GetString()?.Trim()
                            : null,
                        Special = item.TryGetProperty("special", out var spEl) && spEl.ValueKind == JsonValueKind.String
                            ? spEl.GetString()?.Trim()
                            : null,
                        X = item.TryGetProperty("x", out var xEl) && xEl.TryGetSingle(out var xv) && float.IsFinite(xv) ? xv : null,
                        Y = item.TryGetProperty("y", out var yEl) && yEl.TryGetSingle(out var yv) && float.IsFinite(yv) ? yv : null,
                        Size = item.TryGetProperty("size", out var sEl) && sEl.TryGetSingle(out var sv) && float.IsFinite(sv)
                            ? Math.Clamp(sv, 32f, 96f)
                            : null,
                        Accent = item.TryGetProperty("accent", out var aEl) && aEl.ValueKind == JsonValueKind.String
                            ? aEl.GetString()?.Trim()
                            : null,
                        Toggle = item.TryGetProperty("toggle", out var tEl) &&
                                 (tEl.ValueKind == JsonValueKind.True || tEl.ValueKind == JsonValueKind.False)
                            ? tEl.GetBoolean()
                            : null
                    };

                    if (!string.IsNullOrEmpty(entry.Id))
                        preset.Controls.Add(entry);
                }
            }

            if (preset.Controls.Count == 0 && preset.Hide.Count == 0 && !preset.ReplaceDefaults)
                return false;

            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawJson.Trim()));
            hash = Convert.ToHexString(bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string SanitizeToken(string value)
    {
        return value.Replace(";", "").Replace(":", "").Trim();
    }

    private void ShowServerLayoutPrompt(ServerLayoutPreset preset, string hash)
    {
        _pendingServerPreset = preset;
        _pendingServerHash = hash;

        var title = string.IsNullOrWhiteSpace(preset.Name) ? "Server Custom Controls" : preset.Name;
        _serverPromptDesc.Text = $"\"{title}\" ({preset.Controls.Count} controls)";

        _dialogPanel.Visible = false;
        _serverPromptPanel.Visible = true;
        _modalOverlay.Visible = true;
        InvalidateArrange();
    }

    private void AcceptPendingServerLayout()
    {
        var preset = _pendingServerPreset;
        var hash = _pendingServerHash;
        _pendingServerPreset = null;
        _pendingServerHash = string.Empty;
        CloseModalDialog();

        if (preset == null || string.IsNullOrEmpty(hash))
            return;

        ApplyServerPreset(preset, hash);
    }

    private void DeclinePendingServerLayout()
    {
        var hash = _pendingServerHash;
        _pendingServerPreset = null;
        _pendingServerHash = string.Empty;
        CloseModalDialog();

        if (string.IsNullOrEmpty(hash))
            return;

        _currentServerKey ??= ResolveServerKey();
        var store = LoadServerLayoutsStore();
        store[_currentServerKey] = new ServerLayoutRecord
        {
            Decision = "declined",
            ServerLayoutHash = hash
        };
        SaveServerLayoutsStore(store);
    }

    private void RevertToGlobalLayout()
    {
        if (!_usingServerLayout)
            return;

        _currentServerKey ??= ResolveServerKey();
        var store = LoadServerLayoutsStore();
        store[_currentServerKey] = new ServerLayoutRecord
        {
            Decision = "declined",
            ServerLayoutHash = _activeServerLayoutHash
        };
        SaveServerLayoutsStore(store);

        _usingServerLayout = false;
        _activeServerPreset = null;
        _activeServerLayoutHash = string.Empty;
        _pendingNormalizedPositions.Clear();
        UpdateServerLayoutBanner();

        RestoreDefaultButtons();
        LoadSavedLayout();
        InvalidateArrange();
    }

    private void ApplyServerPreset(ServerLayoutPreset preset, string hash)
    {
        _usingServerLayout = true;
        _activeServerPreset = preset;
        _activeServerLayoutHash = hash;
        _pendingNormalizedPositions.Clear();
        UpdateServerLayoutBanner();

        RestoreDefaultButtons();

        var keepIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ctrl in preset.Controls)
        {
            if (ctrl.Id.Equals("stick", StringComparison.OrdinalIgnoreCase))
            {
                if (ctrl.X.HasValue && ctrl.Y.HasValue)
                    SetControlPresetPosition("stick", ctrl.X.Value, ctrl.Y.Value);
                continue;
            }

            keepIds.Add(ctrl.Id);
            var parsedKey = !string.IsNullOrEmpty(ctrl.Key) && Enum.TryParse<Keyboard.Key>(ctrl.Key, true, out var k)
                ? (Keyboard.Key?)k
                : null;
            var parsedSpecial = !string.IsNullOrEmpty(ctrl.Special) &&
                                Enum.TryParse<PojavSpecialAction>(ctrl.Special, true, out var sp)
                ? sp
                : PojavSpecialAction.None;

            var accentColor = TryParseHexColor(ctrl.Accent, out var parsedAccent) ? parsedAccent : (Color?)null;
            var btn = _allButtons.Find(b => b.Id.Equals(ctrl.Id, StringComparison.OrdinalIgnoreCase));
            if (btn == null)
            {
                var label = !string.IsNullOrWhiteSpace(ctrl.Label) ? ctrl.Label : ctrl.Id.ToUpperInvariant();
                btn = CreateButton(label, parsedKey, parsedSpecial, ctrl.Id, isCustom: true, accent: accentColor, isToggle: ctrl.Toggle ?? false);
                btn.IsEditMode = IsEditMode;
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(ctrl.Label))
                    btn.Text = ctrl.Label;
                if (parsedKey.HasValue)
                    btn.ActionKey = parsedKey.Value;
                if (parsedSpecial != PojavSpecialAction.None)
                    btn.SpecialAction = parsedSpecial;
                if (accentColor.HasValue)
                    btn.AccentColor = accentColor.Value;
                if (ctrl.Toggle.HasValue)
                    btn.IsToggle = ctrl.Toggle.Value;
            }

            if (ctrl.Size.HasValue)
                btn.CustomSize = ctrl.Size.Value;

            if (ctrl.X.HasValue && ctrl.Y.HasValue)
                SetControlPresetPosition(btn.Id, ctrl.X.Value, ctrl.Y.Value);
        }

        if (preset.ReplaceDefaults)
        {
            foreach (var defBtn in _defaultButtons)
            {
                if (!ProtectedButtonIds.Contains(defBtn.Id) && !keepIds.Contains(defBtn.Id))
                    _deletedButtonIds.Add(defBtn.Id);
            }
        }

        foreach (var delId in preset.Hide)
        {
            if (!ProtectedButtonIds.Contains(delId))
                _deletedButtonIds.Add(delId);
        }

        for (int i = _allButtons.Count - 1; i >= 0; i--)
        {
            var btn = _allButtons[i];
            if (_deletedButtonIds.Contains(btn.Id))
            {
                _allButtons.RemoveAt(i);
                _clusterContainer.RemoveChild(btn);
            }
        }

        SaveAcceptedServerLayout(SerializeCurrentLayout());
        InvalidateArrange();
    }

    private static bool TryParseHexColor(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        var span = hex.AsSpan().Trim();
        if (span.StartsWith("#"))
            span = span[1..];

        if (span.Length == 6 &&
            byte.TryParse(span[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
            byte.TryParse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
            byte.TryParse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            color = new Color(r, g, b);
            return true;
        }

        if (span.Length == 8 &&
            byte.TryParse(span[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r8) &&
            byte.TryParse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g8) &&
            byte.TryParse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b8) &&
            byte.TryParse(span[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var a8))
        {
            color = new Color(r8, g8, b8, a8);
            return true;
        }

        return false;
    }

    private void SetControlPresetPosition(string id, float x, float y)
    {
        if (x >= 0f && x <= 1.0f && y >= 0f && y <= 1.0f)
        {
            _pendingNormalizedPositions[id] = new Vector2(x, y);
            return;
        }

        var pxPos = new Vector2(Math.Max(0f, x), Math.Max(0f, y));
        if (id.Equals("stick", StringComparison.OrdinalIgnoreCase))
        {
            _thumbstick.CustomPosition = pxPos;
            return;
        }

        var btn = _allButtons.Find(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (btn != null)
            btn.CustomPosition = pxPos;
    }

    private void ApplyPendingNormalizedPositions(Vector2 viewport)
    {
        if (_pendingNormalizedPositions.Count == 0 || viewport.X <= 10f || viewport.Y <= 10f)
            return;

        foreach (var (id, norm) in _pendingNormalizedPositions)
        {
            var pos = new Vector2(norm.X * viewport.X, norm.Y * viewport.Y);
            if (id.Equals("stick", StringComparison.OrdinalIgnoreCase))
            {
                _thumbstick.CustomPosition = pos;
                continue;
            }

            var btn = _allButtons.Find(b => b.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (btn != null)
                btn.CustomPosition = pos;
        }

        _pendingNormalizedPositions.Clear();
        if (_usingServerLayout)
            SaveAcceptedServerLayout(SerializeCurrentLayout());
    }

    private void UpdateServerLayoutBanner()
    {
        _editorBanner.Text = _usingServerLayout ? "EDIT [SERVER LAYOUT]:" : "EDIT CONTROLS:";
        _useGlobalBtn.Visible = _usingServerLayout;
    }

    private void SaveAcceptedServerLayout(string serialized)
    {
        _currentServerKey ??= ResolveServerKey();
        var store = LoadServerLayoutsStore();
        store[_currentServerKey] = new ServerLayoutRecord
        {
            Decision = "accepted",
            ServerLayoutHash = _activeServerLayoutHash,
            SerializedLayout = serialized
        };
        SaveServerLayoutsStore(store);
    }

    private static string? GetServerLayoutsPath()
    {
        var dir = ProgramShared.PathOffset;
        return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, ServerLayoutsFileName);
    }

    private static Dictionary<string, ServerLayoutRecord> LoadServerLayoutsStore()
    {
        try
        {
            var path = GetServerLayoutsPath();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return new Dictionary<string, ServerLayoutRecord>(StringComparer.OrdinalIgnoreCase);

            var json = File.ReadAllText(path);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, ServerLayoutRecord>>(json, JsonOptions);
            return parsed != null
                ? new Dictionary<string, ServerLayoutRecord>(parsed, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, ServerLayoutRecord>(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, ServerLayoutRecord>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void SaveServerLayoutsStore(Dictionary<string, ServerLayoutRecord> store)
    {
        try
        {
            var path = GetServerLayoutsPath();
            if (string.IsNullOrEmpty(path))
                return;

            var tmpPath = path + ".tmp";
            File.WriteAllText(tmpPath, JsonSerializer.Serialize(store, JsonOptions));
            File.Move(tmpPath, path, true);
        }
        catch { }
    }
}
