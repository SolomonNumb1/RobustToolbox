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
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Maths;


namespace Robust.Client.UserInterface.Mobile;

public sealed partial class MobileControlsOverlay : Control
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IUserInterfaceManagerInternal _uiMgr = default!;
    [Dependency] private readonly IClyde _clyde = default!;
    [Dependency] private readonly IResourceManager _res = default!;
    [Dependency] private readonly IBaseClient _client = default!;


    public static bool IsEditMode { get; private set; }

    private readonly VirtualThumbstick _thumbstick;
    public static bool IsSecondaryActive { get; set; }
    private static PojavActionButton? _staticSecButton;

    public static void ResetSecondaryMode()
    {
        IsSecondaryActive = false;
        if (_staticSecButton != null)
        {
            _staticSecButton.ResetToggle();
        }
    }

    public static bool IsExamActive { get; set; }
    private static PojavActionButton? _staticExamButton;

    public static void ResetExamMode()
    {
        IsExamActive = false;
        if (_staticExamButton != null && _staticExamButton.IsToggled)
        {
            _staticExamButton.ResetToggle();
        }
        else if (IoCManager.Resolve<IInputManager>().IsKeyDown(Keyboard.Key.Shift))
        {
            IoCManager.Resolve<IInputManager>().KeyUp(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, false, false, 0));
        }
    }

    public static bool IsPullActive { get; set; }
    private static PojavActionButton? _staticPullButton;

    public static void ResetPullMode()
    {
        IsPullActive = false;
        if (_staticPullButton != null && _staticPullButton.IsToggled)
        {
            _staticPullButton.ResetToggle();
        }
        else if (IoCManager.Resolve<IInputManager>().IsKeyDown(Keyboard.Key.Control))
        {
            IoCManager.Resolve<IInputManager>().KeyUp(new KeyEventArgs(Keyboard.Key.Control, false, false, false, false, false, 0));
        }
    }

    public static bool IsAltActive { get; set; }
    private static PojavActionButton? _staticAltButton;

    public static void ResetAltMode()
    {
        IsAltActive = false;
        if (_staticAltButton != null && _staticAltButton.IsToggled)
        {
            _staticAltButton.ResetToggle();
        }
        else if (IoCManager.Resolve<IInputManager>().IsKeyDown(Keyboard.Key.Alt))
        {
            IoCManager.Resolve<IInputManager>().KeyUp(new KeyEventArgs(Keyboard.Key.Alt, false, false, false, false, false, 0));
        }
    }

    private readonly PojavActionButton _pullButton;
    private readonly PojavActionButton _examButton;

    private readonly PojavActionButton _useButton;
    private readonly PojavActionButton _interactButton;
    private readonly PojavActionButton _secButton;
    private readonly PojavActionButton _handButton;
    private readonly PojavActionButton _dropButton;
    private readonly PojavActionButton _altButton;
    private readonly PojavActionButton _bagButton;
    private readonly PojavActionButton _throwButton;

    private readonly Dictionary<long, Control> _claimedTouches = new();



    private readonly PojavActionButton _escButton;
    private readonly PojavActionButton _keybButton;
    private readonly PojavActionButton _editButton;
    private readonly PojavActionButton _hideButton;

    private readonly Control _clusterContainer;
    private readonly Control _topUtilityContainer;
    private readonly Control _editorBarContainer;
    private readonly Label _editorBanner;
    private readonly Button _addBtn;
    private readonly Button _scaleMinusBtn;
    private readonly Button _scalePlusBtn;
    private readonly Button _resetBtn;
    private readonly Button _useGlobalBtn;
    private readonly Button _doneBtn;

    private readonly Control _modalOverlay = new()
    {
        Visible = false,
        MouseFilter = MouseFilterMode.Stop,
        HorizontalExpand = true,
        VerticalExpand = true
    };
    private readonly PanelContainer _dialogPanel = new();
    private readonly Label _dialogTitle = new()
    {
        Text = "BUTTON SETTINGS",
        FontColorOverride = new Color(255, 215, 0),
        HorizontalAlignment = HAlignment.Center
    };
    private readonly LineEdit _dialogNameInput = new() { HorizontalExpand = true, MinSize = new Vector2(140, 32) };
    private readonly LineEdit _dialogKeyInput = new() { HorizontalExpand = true, MinSize = new Vector2(140, 32) };
    private readonly Label _sizeDisplayLabel = new()
    {
        Text = "50 px",
        MinSize = new Vector2(60, 0),
        HorizontalAlignment = HAlignment.Center,
        VerticalAlignment = VAlignment.Center
    };
    private readonly Button _saveBtn = new() { Text = "SAVE" };
    private readonly Button _deleteBtn = new() { Text = "DELETE BUTTON" };
    private readonly Button _cancelBtn = new() { Text = "CANCEL" };

    private PojavActionButton? _currentEditingButton;
    private float _dialogButtonSize = 50f;
    private string _lastSelectedQuickKey = "";

    private bool _controlsHidden;
    private readonly List<PojavActionButton> _allButtons = new();
    private readonly List<PojavActionButton> _defaultButtons = new();
    private readonly HashSet<string> _deletedButtonIds = new();
    private readonly Dictionary<string, Vector2> _savedPositions = new();
    private readonly Dictionary<string, float> _savedSizes = new();

    private Control? _currentlyDraggingControl;
    private Vector2? _dragTouchOffset;
    private Vector2 _dragStartPos;
    private bool _hasDraggedCurrent;

    public MobileControlsOverlay()
    {
        IoCManager.InjectDependencies(this);

        MouseFilter = MouseFilterMode.Ignore;
        HorizontalExpand = true;
        VerticalExpand = true;

        _clusterContainer = new Control
        {
            MouseFilter = MouseFilterMode.Ignore,
            HorizontalExpand = true,
            VerticalExpand = true
        };
        AddChild(_clusterContainer);

        _thumbstick = new VirtualThumbstick();
        _thumbstick.OnPositionChanged += SaveLayout;
        _thumbstick.OnStickSteering += () =>
        {
            if (IsExamActive || IoCManager.Resolve<IInputManager>().IsKeyDown(Keyboard.Key.Shift))
            {
                ResetExamMode();
            }
        };
        _clusterContainer.AddChild(_thumbstick);

        _pullButton = CreateButton("PULL", Keyboard.Key.Control, id: "pull", accent: new Color(155, 89, 182), isToggle: true);
        _pullButton.OnPressed = () =>
        {
            IsPullActive = _pullButton.IsToggled;
        };
        _pullButton.OnReleased = () =>
        {
            IsPullActive = false;
        };
        _staticPullButton = _pullButton;

        _examButton = CreateButton("EXAM", Keyboard.Key.Shift, id: "exam", accent: new Color(52, 152, 219), isToggle: true);
        _examButton.OnPressed = () =>
        {
            IsExamActive = _examButton.IsToggled;
        };
        _examButton.OnReleased = () =>
        {
            IsExamActive = false;
        };
        _staticExamButton = _examButton;

        _useButton = CreateButton("USE", Keyboard.Key.Z, id: "use", accent: new Color(0, 180, 216));
        _interactButton = CreateButton("INTER", Keyboard.Key.E, id: "inter", accent: new Color(46, 204, 113));
        _secButton = CreateButton("SEC", null, PojavSpecialAction.Secondary, id: "sec", accent: new Color(230, 126, 34), isToggle: true);
        _secButton.OnPressed = () =>
        {
            IsSecondaryActive = _secButton.IsToggled;
        };
        _staticSecButton = _secButton;
        _handButton = CreateButton("HAND", Keyboard.Key.X, id: "hand", accent: new Color(243, 156, 18));
        _dropButton = CreateButton("DROP", Keyboard.Key.Q, id: "drop", accent: new Color(231, 76, 60));
        _altButton = CreateButton("ALT", Keyboard.Key.Alt, id: "alt", accent: new Color(241, 196, 15), isToggle: true);
        _altButton.OnPressed = () =>
        {
            IsAltActive = _altButton.IsToggled;
        };
        _altButton.OnReleased = () =>
        {
            IsAltActive = false;
        };
        _staticAltButton = _altButton;
        _bagButton = CreateButton("BAG", Keyboard.Key.V, id: "bag", accent: new Color(26, 188, 156));
        _throwButton = CreateButton("THROW", null, PojavSpecialAction.Throw, id: "throw", accent: new Color(230, 81, 0));

        _defaultButtons.AddRange(_allButtons);

        _editorBarContainer = new Control
        {
            Visible = false,
            MouseFilter = MouseFilterMode.Stop,
            HorizontalExpand = true
        };
        AddChild(_editorBarContainer);

        var barPanel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = new Color(15, 18, 26, 235),
                BorderColor = new Color(255, 215, 0, 240),
                BorderThickness = new Thickness(2)
            }
        };
        _editorBarContainer.AddChild(barPanel);

        var barLayout = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Margin = new Thickness(8, 4)
        };
        barPanel.AddChild(barLayout);

        _editorBanner = new Label
        {
            Text = "EDIT CONTROLS:",
            FontColorOverride = new Color(255, 230, 100),
            VerticalAlignment = VAlignment.Center
        };
        barLayout.AddChild(_editorBanner);

        _addBtn = new Button { Text = "+ BUTTON" };
        _addBtn.OnPressed += _ => OpenAddButtonDialog();
        barLayout.AddChild(_addBtn);

        _scaleMinusBtn = new Button { Text = "SCALE -" };
        _scaleMinusBtn.OnPressed += _ => AdjustScale(-0.1f);
        barLayout.AddChild(_scaleMinusBtn);

        _scalePlusBtn = new Button { Text = "SCALE +" };
        _scalePlusBtn.OnPressed += _ => AdjustScale(0.1f);
        barLayout.AddChild(_scalePlusBtn);

        _resetBtn = new Button { Text = "RESET" };
        _resetBtn.OnPressed += _ => ResetToDefaultLayout();
        barLayout.AddChild(_resetBtn);

        _useGlobalBtn = new Button { Text = "USE GLOBAL", Visible = false };
        _useGlobalBtn.OnPressed += _ => RevertToGlobalLayout();
        barLayout.AddChild(_useGlobalBtn);

        _doneBtn = new Button { Text = "DONE" };
        _doneBtn.OnPressed += _ => ToggleEditMode();
        barLayout.AddChild(_doneBtn);

        _topUtilityContainer = new Control
        {
            MouseFilter = MouseFilterMode.Ignore,
            HorizontalExpand = true,
            VerticalExpand = true
        };
        AddChild(_topUtilityContainer);

        _escButton = CreateUtilityButton("ESC", Keyboard.Key.Escape, id: "esc");
        _keybButton = CreateUtilityButton("KEYB", null, PojavSpecialAction.KeyboardToggle, id: "keyb");

        _editButton = CreateUtilityButton("EDIT", null, PojavSpecialAction.Custom, id: "edit");
        _editButton.OnPressed = ToggleEditMode;

        _hideButton = CreateUtilityButton("HIDE", null, PojavSpecialAction.Custom, id: "hide");
        _hideButton.OnPressed = ToggleControlsVisibility;

        AddChild(_modalOverlay);

        _dialogPanel.PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = new Color(18, 22, 32, 245),
            BorderColor = new Color(255, 215, 0, 240),
            BorderThickness = new Thickness(2)
        };
        _modalOverlay.AddChild(_dialogPanel);

        var dialogContent = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(14, 12)
        };
        _dialogPanel.AddChild(dialogContent);
        dialogContent.AddChild(_dialogTitle);

        var nameRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8
        };
        nameRow.AddChild(new Label { Text = "Button Label:", MinSize = new Vector2(100, 0), VerticalAlignment = VAlignment.Center });
        nameRow.AddChild(_dialogNameInput);
        dialogContent.AddChild(nameRow);

        dialogContent.AddChild(new Label { Text = "Quick Key Preset:", FontColorOverride = new Color(200, 200, 200) });
        var quickRow1 = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        string[] row1Keys = ["E", "Z", "Q", "V", "X", "R", "F", "C", "Space"];
        foreach (var k in row1Keys)
        {
            var btn = new Button { Text = k, MinSize = new Vector2(36, 28) };
            var keyVal = k;
            btn.OnPressed += _ => SetDialogKey(keyVal);
            quickRow1.AddChild(btn);
        }
        dialogContent.AddChild(quickRow1);

        var quickRow2 = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        string[] row2Keys = ["Shift", "Control", "Alt", "U", "Y", "G", "T", "1", "2", "3", "Return"];
        foreach (var k in row2Keys)
        {
            var btn = new Button { Text = k, MinSize = new Vector2(36, 28) };
            var keyVal = k;
            btn.OnPressed += _ => SetDialogKey(keyVal);
            quickRow2.AddChild(btn);
        }
        dialogContent.AddChild(quickRow2);

        var keyRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8
        };
        keyRow.AddChild(new Label { Text = "Key Code:", MinSize = new Vector2(100, 0), VerticalAlignment = VAlignment.Center });
        keyRow.AddChild(_dialogKeyInput);
        dialogContent.AddChild(keyRow);

        var sizeRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8
        };
        sizeRow.AddChild(new Label { Text = "Button Size:", MinSize = new Vector2(100, 0), VerticalAlignment = VAlignment.Center });
        var sizeMinus = new Button { Text = " - ", MinSize = new Vector2(36, 28) };
        sizeMinus.OnPressed += _ =>
        {
            _dialogButtonSize = Math.Clamp(_dialogButtonSize - 6f, 32f, 96f);
            _sizeDisplayLabel.Text = $"{_dialogButtonSize:F0} px";
        };
        sizeRow.AddChild(sizeMinus);
        sizeRow.AddChild(_sizeDisplayLabel);

        var sizePlus = new Button { Text = " + ", MinSize = new Vector2(36, 28) };
        sizePlus.OnPressed += _ =>
        {
            _dialogButtonSize = Math.Clamp(_dialogButtonSize + 6f, 32f, 96f);
            _sizeDisplayLabel.Text = $"{_dialogButtonSize:F0} px";
        };
        sizeRow.AddChild(sizePlus);
        dialogContent.AddChild(sizeRow);

        var actionsRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 10,
            HorizontalAlignment = HAlignment.Right
        };
        dialogContent.AddChild(actionsRow);

        _deleteBtn.OnPressed += _ => DeleteCurrentButton();
        actionsRow.AddChild(_deleteBtn);

        _cancelBtn.OnPressed += _ => CloseModalDialog();
        actionsRow.AddChild(_cancelBtn);

        _saveBtn.OnPressed += _ => SaveButtonFromDialog();
        actionsRow.AddChild(_saveBtn);

        LoadSavedLayout();
        UpdateStyling();
        InitializeServerLayoutPrompt();
        DumpMobileDebugInfo();
    }

    private PojavActionButton CreateButton(
        string text,
        Keyboard.Key? actionKey = null,
        PojavSpecialAction special = PojavSpecialAction.None,
        string id = "",
        bool isCustom = false,
        Color? accent = null,
        bool isToggle = false)
    {
        var btn = new PojavActionButton(text, actionKey, special, id, isCustom)
        {
            AccentColor = accent ?? new Color(210, 210, 210),
            IsToggle = isToggle
        };
        btn.OnPositionChanged += SaveLayout;
        btn.OnConfigureRequested += OpenConfigureButtonDialog;
        _allButtons.Add(btn);
        _clusterContainer.AddChild(btn);
        return btn;
    }

    private PojavActionButton CreateUtilityButton(string text, Keyboard.Key? actionKey = null, PojavSpecialAction special = PojavSpecialAction.None, string id = "")
    {
        var btn = new PojavActionButton(text, actionKey, special, id, isCustom: false);
        _topUtilityContainer.AddChild(btn);
        return btn;
    }

    private void SetDialogKey(string keyName)
    {
        _dialogKeyInput.Text = keyName;
        if (string.IsNullOrWhiteSpace(_dialogNameInput.Text) || _dialogNameInput.Text == _lastSelectedQuickKey)
        {
            _dialogNameInput.Text = keyName.ToUpperInvariant();
        }
        _lastSelectedQuickKey = keyName;
    }

    private void OpenAddButtonDialog()
    {
        _currentEditingButton = null;
        _dialogTitle.Text = "ADD NEW BUTTON";
        _dialogTitle.FontColorOverride = new Color(255, 215, 0);

        _dialogNameInput.Text = "E";
        _dialogKeyInput.Text = "E";
        _lastSelectedQuickKey = "E";
        _dialogButtonSize = 52f;
        _sizeDisplayLabel.Text = "52 px";

        _saveBtn.Text = "CREATE";
        _deleteBtn.Visible = false;

        _serverPromptPanel.Visible = false;
        _dialogPanel.Visible = true;
        _modalOverlay.Visible = true;
    }

    private void OpenConfigureButtonDialog(PojavActionButton btn)
    {
        _currentEditingButton = btn;
        _dialogTitle.Text = $"BUTTON SETTINGS: {btn.Text}";
        _dialogTitle.FontColorOverride = new Color(255, 230, 100);

        _dialogNameInput.Text = btn.Text;
        _dialogKeyInput.Text = btn.ActionKey?.ToString() ?? (btn.SpecialAction != PojavSpecialAction.None ? btn.SpecialAction.ToString() : "");
        _lastSelectedQuickKey = "";
        _dialogButtonSize = btn.CustomSize ?? 50f;
        _sizeDisplayLabel.Text = $"{_dialogButtonSize:F0} px";

        _saveBtn.Text = "SAVE";
        _deleteBtn.Visible = true;

        _serverPromptPanel.Visible = false;
        _dialogPanel.Visible = true;
        _modalOverlay.Visible = true;
    }

    private void CloseModalDialog()
    {
        _modalOverlay.Visible = false;
        _dialogPanel.Visible = false;
        _serverPromptPanel.Visible = false;
        _currentEditingButton = null;
    }

    private void SaveButtonFromDialog()
    {
        var name = string.IsNullOrWhiteSpace(_dialogNameInput.Text) ? "BTN" : _dialogNameInput.Text.Trim();
        var keyText = _dialogKeyInput.Text.Trim();

        Keyboard.Key? key = null;
        if (Enum.TryParse<Keyboard.Key>(keyText, true, out var parsedKey))
        {
            key = parsedKey;
        }

        if (_currentEditingButton == null)
        {
            var id = $"custom_{Guid.NewGuid().ToString()[..6]}";
            var newBtn = CreateButton(name, key, PojavSpecialAction.None, id, isCustom: true);
            newBtn.IsEditMode = IsEditMode;
            newBtn.CustomSize = _dialogButtonSize;

            var center = (Size.X > 0 && Size.Y > 0) ? Size / 2f : new Vector2(400, 300);
            newBtn.CustomPosition = center;
        }
        else
        {
            _currentEditingButton.Text = name;
            if (key.HasValue)
            {
                _currentEditingButton.ActionKey = key.Value;
            }
            _currentEditingButton.CustomSize = _dialogButtonSize;
        }

        CloseModalDialog();
        SaveLayout();
        InvalidateArrange();
    }

    private void DeleteCurrentButton()
    {
        if (_currentEditingButton == null)
            return;

        var btn = _currentEditingButton;
        if (btn == _editButton || btn == _hideButton || btn == _escButton || btn == _keybButton)
            return;

        _deletedButtonIds.Add(btn.Id);
        _allButtons.Remove(btn);
        _clusterContainer.RemoveChild(btn);

        CloseModalDialog();
        SaveLayout();
        InvalidateArrange();
    }

    public void StartDragging(Control control, Vector2 touchOffsetInControl, Vector2 initialGlobalPos)
    {
        if (!IsEditMode)
            return;

        _currentlyDraggingControl = control;
        _dragStartPos = initialGlobalPos;
        _dragTouchOffset = touchOffsetInControl;
        _hasDraggedCurrent = false;
    }

    protected internal override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (IsEditMode && _currentlyDraggingControl != null && _dragTouchOffset != null)
        {
            var delta = args.GlobalPosition - _dragStartPos;
            if (delta.LengthSquared() > 16f)
            {
                _hasDraggedCurrent = true;
            }

            var parentGlobal = _clusterContainer.GlobalPosition;
            var newGlobal = args.GlobalPosition - _dragTouchOffset.Value;
            var newLocal = newGlobal - parentGlobal;

            if (_currentlyDraggingControl is PojavActionButton btn)
            {
                btn.CustomPosition = newLocal;
                btn.Arrange(new UIBox2(newLocal, newLocal + btn.Size));
            }
            else if (_currentlyDraggingControl is VirtualThumbstick stick)
            {
                stick.CustomPosition = newLocal;
                stick.Arrange(new UIBox2(newLocal, newLocal + stick.Size));
            }

            SaveLayout();
        }
    }

    protected internal override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function == EngineKeyFunctions.UIClick)
        {
            if (IsEditMode && _currentlyDraggingControl != null)
            {
                var dragged = _currentlyDraggingControl;
                var wasDragged = _hasDraggedCurrent;
                _currentlyDraggingControl = null;
                _dragTouchOffset = null;
                SaveLayout();
                InvalidateArrange();

                if (!wasDragged && dragged is PojavActionButton btn)
                {
                    OpenConfigureButtonDialog(btn);
                }
                args.Handle();
                return;
            }
        }
    }

    private void ToggleEditMode()
    {
        IsEditMode = !IsEditMode;
        System.Console.WriteLine($"[MobileEdit] ToggleEditMode now={IsEditMode} buttons={_allButtons.Count}");
        MouseFilter = IsEditMode ? MouseFilterMode.Stop : MouseFilterMode.Ignore;
        _editorBarContainer.Visible = IsEditMode;
        _editButton.Text = IsEditMode ? "DONE" : "EDIT";

        _thumbstick.IsEditMode = IsEditMode;
        foreach (var btn in _allButtons)
        {
            btn.IsEditMode = IsEditMode;
        }

        if (!IsEditMode)
        {
            _currentlyDraggingControl = null;
            _dragTouchOffset = null;
            CloseModalDialog();
            SaveLayout();
        }

        InvalidateArrange();
    }

    private void AdjustScale(float delta)
    {
        var current = _cfg.GetCVar(CVars.MobileControlsScale);
        var updated = Math.Clamp(current + delta, 0.6f, 3.0f);
        _cfg.SetCVar(CVars.MobileControlsScale, updated);
        UpdateStyling();
        InvalidateArrange();
    }

    private void ResetToDefaultLayout()
    {
        if (_usingServerLayout && _activeServerPreset != null)
        {
            ApplyServerPreset(_activeServerPreset, _activeServerLayoutHash);
            return;
        }

        _cfg.SetCVar(CVars.MobileControlsLayout, string.Empty);
        RestoreDefaultButtons();
        InvalidateArrange();
    }

    private void RestoreDefaultButtons()
    {
        _savedPositions.Clear();
        _savedSizes.Clear();
        _deletedButtonIds.Clear();

        for (int i = _allButtons.Count - 1; i >= 0; i--)
        {
            var btn = _allButtons[i];
            if (btn.IsCustom)
            {
                _allButtons.RemoveAt(i);
                _clusterContainer.RemoveChild(btn);
            }
        }

        foreach (var defBtn in _defaultButtons)
        {
            if (!_allButtons.Contains(defBtn))
            {
                _allButtons.Add(defBtn);
                _clusterContainer.AddChild(defBtn);
            }
            defBtn.CustomPosition = null;
            defBtn.CustomSize = null;
            defBtn.IsEditMode = IsEditMode;
        }

        _thumbstick.CustomPosition = null;
    }

    private void ToggleControlsVisibility()
    {
        _controlsHidden = !_controlsHidden;
        _clusterContainer.Visible = !_controlsHidden;
        _editButton.Visible = !_controlsHidden;
        _hideButton.Text = _controlsHidden ? "SHOW" : "HIDE";

        if (_controlsHidden)
        {
            _thumbstick.ReleaseStick();
            foreach (var btn in _allButtons)
            {
                btn.Release();
            }
        }
    }

    public bool HandleTouch(TouchFingerEventArgs args)
    {
        if (!VisibleInTree)
            return false;

        if (_modalOverlay.Visible || IsEditMode)
            return false;

        switch (args.Action)
        {
            case TouchFingerAction.Down:
            {
                var stickPos = args.Coordinates.Position / _thumbstick.UIScale - _thumbstick.GlobalPosition;
                if (_thumbstick.VisibleInTree && _thumbstick.HasPoint(stickPos))
                {
                    _claimedTouches[args.FingerId] = _thumbstick;
                    _thumbstick.OnTouchDown(args.FingerId, stickPos);
                    return true;
                }

                for (int i = _allButtons.Count - 1; i >= 0; i--)
                {
                    var btn = _allButtons[i];
                    var btnPos = args.Coordinates.Position / btn.UIScale - btn.GlobalPosition;
                    if (btn.VisibleInTree && btn.HasPoint(btnPos))
                    {
                        _claimedTouches[args.FingerId] = btn;
                        btn.OnTouchDown(args.FingerId);
                        return true;
                    }
                }

                PojavActionButton[] topBtns = [_editButton, _hideButton, _escButton, _keybButton];
                foreach (var btn in topBtns)
                {
                    var btnPos = args.Coordinates.Position / btn.UIScale - btn.GlobalPosition;
                    if (btn.VisibleInTree && btn.HasPoint(btnPos))
                    {
                        _claimedTouches[args.FingerId] = btn;
                        btn.OnTouchDown(args.FingerId);
                        return true;
                    }
                }

                return false;
            }

            case TouchFingerAction.Motion:
            {
                if (_claimedTouches.TryGetValue(args.FingerId, out var target))
                {
                    if (target is VirtualThumbstick stick)
                    {
                        var stickPos = args.Coordinates.Position / stick.UIScale - stick.GlobalPosition;
                        stick.OnTouchMove(args.FingerId, stickPos);
                    }
                    return true;
                }

                return false;
            }

            case TouchFingerAction.Up:
            case TouchFingerAction.Cancel:
            {
                if (_claimedTouches.Remove(args.FingerId, out var target))
                {
                    if (target is VirtualThumbstick stick)
                    {
                        stick.OnTouchUp(args.FingerId);
                    }
                    else if (target is PojavActionButton btn)
                    {
                        btn.OnTouchUp(args.FingerId);
                    }
                    return true;
                }

                return false;
            }
        }

        return false;
    }


    public void UpdateStyling()
    {
        var opacity = Math.Clamp(_cfg.GetCVar(CVars.MobileControlsOpacity), 0.2f, 1.0f);
        Modulate = new Color(1f, 1f, 1f, opacity);

        var enabled = _cfg.GetCVar(CVars.MobileTouchControls);
        Visible = enabled;
    }

    private void LoadSavedLayout()
    {
        ApplySerializedLayout(_cfg.GetCVar(CVars.MobileControlsLayout));
    }

    private void ApplySerializedLayout(string? serialized)
    {
        if (string.IsNullOrWhiteSpace(serialized))
            return;

        var entries = serialized.Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var entry in entries)
        {
            var parts = entry.Split(':');
            if (parts.Length < 2) continue;

            if (parts[0] == "stick" && parts.Length >= 2)
            {
                var coords = parts[1].Split(',');
                if (coords.Length == 2 &&
                    float.TryParse(coords[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var sx) &&
                    float.TryParse(coords[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var sy))
                {
                    _thumbstick.CustomPosition = new Vector2(sx, sy);
                }
                continue;
            }

            if (parts[0] == "del" && parts.Length >= 2)
            {
                var delId = parts[1];
                if (delId != "edit" && delId != "hide" && delId != "esc" && delId != "keyb")
                {
                    _deletedButtonIds.Add(delId);
                }
                continue;
            }

            if (parts[0] == "custom" && parts.Length >= 5)
            {
                var id = parts[1];
                var text = parts[2];
                Keyboard.Key? key = Enum.TryParse<Keyboard.Key>(parts[3], true, out var parsedKey) ? parsedKey : null;
                var coords = parts[4].Split(',');
                if (coords.Length == 2 &&
                    float.TryParse(coords[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var cx) &&
                    float.TryParse(coords[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var cy))
                {
                    float? cSize = null;
                    if (parts.Length >= 6 && float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var ps))
                    {
                        cSize = ps;
                    }
                    var customBtn = CreateButton(text, key, PojavSpecialAction.None, id, isCustom: true);
                    customBtn.CustomPosition = new Vector2(cx, cy);
                    customBtn.CustomSize = cSize;
                }
                continue;
            }

            if (parts[0] == "btn" && parts.Length >= 5)
            {
                var id = parts[1];
                var text = parts[2];
                Keyboard.Key? key = Enum.TryParse<Keyboard.Key>(parts[3], true, out var parsedKey) ? parsedKey : null;
                var coords = parts[4].Split(',');
                float? cSize = null;
                if (parts.Length >= 6 && float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var ps))
                {
                    cSize = ps;
                }

                var existing = _allButtons.Find(b => b.Id == id);
                if (existing != null)
                {
                    if (!string.IsNullOrWhiteSpace(text)) existing.Text = text;
                    if (key.HasValue) existing.ActionKey = key.Value;
                    if (coords.Length == 2 &&
                        float.TryParse(coords[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var bx) &&
                        float.TryParse(coords[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var by))
                    {
                        existing.CustomPosition = new Vector2(bx, by);
                    }
                    if (cSize.HasValue) existing.CustomSize = cSize;
                }
                continue;
            }

            var btnId = parts[0];
            var bCoords = parts[1].Split(',');
            if (bCoords.Length == 2 &&
                float.TryParse(bCoords[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var obx) &&
                float.TryParse(bCoords[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var oby))
            {
                _savedPositions[btnId] = new Vector2(obx, oby);
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var bs))
                {
                    _savedSizes[btnId] = bs;
                }
            }
        }

        _deletedButtonIds.Remove("edit");
        _deletedButtonIds.Remove("hide");
        _deletedButtonIds.Remove("esc");
        _deletedButtonIds.Remove("keyb");

        for (int i = _allButtons.Count - 1; i >= 0; i--)
        {
            var btn = _allButtons[i];
            if (_deletedButtonIds.Contains(btn.Id))
            {
                _allButtons.RemoveAt(i);
                _clusterContainer.RemoveChild(btn);
            }
        }

        foreach (var btn in _allButtons)
        {
            if (_savedPositions.TryGetValue(btn.Id, out var pos))
                btn.CustomPosition = pos;
            if (_savedSizes.TryGetValue(btn.Id, out var size))
                btn.CustomSize = size;
        }
    }

    private void SaveLayout()
    {
        var serialized = SerializeCurrentLayout();
        if (_usingServerLayout)
        {
            SaveAcceptedServerLayout(serialized);
        }
        else
        {
            _cfg.SetCVar(CVars.MobileControlsLayout, serialized);
        }
        DumpMobileDebugInfo();
    }

    private string SerializeCurrentLayout()
    {
        var parts = new List<string>();

        if (_thumbstick.CustomPosition.HasValue)
        {
            var p = _thumbstick.CustomPosition.Value;
            parts.Add($"stick:{p.X.ToString("F1", CultureInfo.InvariantCulture)},{p.Y.ToString("F1", CultureInfo.InvariantCulture)}");
        }

        foreach (var delId in _deletedButtonIds)
        {
            if (delId == "edit" || delId == "hide" || delId == "esc" || delId == "keyb")
                continue;
            parts.Add($"del:{delId}");
        }

        foreach (var btn in _allButtons)
        {
            if (btn == _editButton || btn == _hideButton || btn == _escButton || btn == _keybButton)
                continue;

            var posX = btn.CustomPosition?.X ?? btn.DefaultPosition.X;
            var posY = btn.CustomPosition?.Y ?? btn.DefaultPosition.Y;
            var sizeStr = btn.CustomSize.HasValue ? $":{btn.CustomSize.Value.ToString("F0", CultureInfo.InvariantCulture)}" : "";

            if (btn.IsCustom)
            {
                var keyStr = btn.ActionKey?.ToString() ?? "None";
                parts.Add($"custom:{btn.Id}:{btn.Text}:{keyStr}:{posX.ToString("F1", CultureInfo.InvariantCulture)},{posY.ToString("F1", CultureInfo.InvariantCulture)}{sizeStr}");
            }
            else
            {
                var keyStr = btn.ActionKey?.ToString() ?? (btn.SpecialAction != PojavSpecialAction.None ? btn.SpecialAction.ToString() : "None");
                parts.Add($"btn:{btn.Id}:{btn.Text}:{keyStr}:{posX.ToString("F1", CultureInfo.InvariantCulture)},{posY.ToString("F1", CultureInfo.InvariantCulture)}{sizeStr}");
            }
        }

        return string.Join(";", parts);
    }

    /// <summary>
    /// Writes current touch-control state where the launcher crash reporter
    /// can pick it up (separate process, same files dir). Proves the overlay
    /// constructed and shows exact positions/scales.
    /// </summary>
    private void DumpMobileDebugInfo()
    {
        try
        {
            var dir = ProgramShared.PathOffset;
            if (string.IsNullOrEmpty(dir))
                return;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"utc={DateTime.UtcNow:O}");
            sb.AppendLine($"overlay_constructed=true");
            sb.AppendLine($"mobile.touch_controls={_cfg.GetCVar(CVars.MobileTouchControls)}");
            sb.AppendLine($"mobile.controls_scale={_cfg.GetCVar(CVars.MobileControlsScale).ToString(CultureInfo.InvariantCulture)}");
            sb.AppendLine($"mobile.controls_opacity={_cfg.GetCVar(CVars.MobileControlsOpacity).ToString(CultureInfo.InvariantCulture)}");
            sb.AppendLine($"mobile.controls_layout={_cfg.GetCVar(CVars.MobileControlsLayout)}");
            sb.AppendLine($"display.uiScale={_cfg.GetCVar(CVars.DisplayUIScale).ToString(CultureInfo.InvariantCulture)}");
            sb.AppendLine($"stick_default={_thumbstick.DefaultPosition} stick_custom={_thumbstick.CustomPosition?.ToString() ?? "<none>"}");
            sb.AppendLine($"stick_size={_thumbstick.Size} overlay_size={Size} overlay_visible={Visible}");
            File.WriteAllText(Path.Combine(dir, "mobile-controls-debug.txt"), sb.ToString());
        }
        catch { }
    }

    private void ArrangeChild(Control control, Vector2 defaultPos, Vector2 defaultSize, Vector2 viewport)
    {
        Vector2 pos;
        Vector2 size = defaultSize;

        if (control is PojavActionButton btn)
        {
            btn.DefaultPosition = defaultPos;
            if (btn.CustomPosition.HasValue)
            {
                var cp = btn.CustomPosition.Value;
                if (cp.X < -50f || cp.Y < -50f || cp.X > 4000f || cp.Y > 4000f)
                {
                    btn.CustomPosition = null;
                }
            }
            pos = btn.CustomPosition ?? defaultPos;
            if (btn.CustomSize.HasValue)
            {
                var s = btn.CustomSize.Value;
                size = new Vector2(s, s);
            }
        }
        else if (control is VirtualThumbstick stick)
        {
            stick.DefaultPosition = defaultPos;
            if (stick.CustomPosition.HasValue)
            {
                var cp = stick.CustomPosition.Value;
                if (cp.X < -50f || cp.Y < -50f || cp.X > 4000f || cp.Y > 4000f)
                {
                    stick.CustomPosition = null;
                }
            }
            pos = stick.CustomPosition ?? defaultPos;
        }
        else
        {
            pos = defaultPos;
        }

        // Mobile: never arrange off-screen (stale saved coords from another
        // orientation, or a foreign layout format, used to lose controls).
        var maxPos = viewport - size;
        if (maxPos.X < 0f) maxPos.X = 0f;
        if (maxPos.Y < 0f) maxPos.Y = 0f;
        pos = new Vector2(Math.Clamp(pos.X, 0f, maxPos.X), Math.Clamp(pos.Y, 0f, maxPos.Y));

        control.Arrange(new UIBox2(pos, pos + size));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        ApplyPendingNormalizedPositions(finalSize);

        _clusterContainer.Arrange(new UIBox2(Vector2.Zero, finalSize));
        _topUtilityContainer.Arrange(new UIBox2(Vector2.Zero, finalSize));

        var scale = Math.Clamp(_cfg.GetCVar(CVars.MobileControlsScale), 0.6f, 3.0f);
        var stickScale = Math.Clamp(_cfg.GetCVar(CVars.MobileThumbstickScale), 0.5f, 2.0f);

        var stickRadius = 75f * scale * stickScale;
        var stickDiameter = stickRadius * 2f;
        var stickMarginX = 35f * scale;

        _thumbstick.Radius = stickRadius;
        _thumbstick.KnobRadius = 32f * scale * stickScale;
        _thumbstick.Deadzone = 10f * scale * stickScale;

        var stickCenterY = finalSize.Y * 0.66f;
        var defaultStickY = stickCenterY - stickRadius;
        var defaultStickPos = new Vector2(stickMarginX, defaultStickY);
        var stickSize = new Vector2(stickDiameter + 20f, stickDiameter + 20f);
        ArrangeChild(_thumbstick, defaultStickPos, stickSize, finalSize);

        var useSize = 54f * scale;
        var useDefPos = new Vector2(finalSize.X - useSize - 56f * scale, finalSize.Y * 0.56f);
        ArrangeChild(_useButton, useDefPos, new Vector2(useSize, useSize), finalSize);

        var interSize = 48f * scale;
        var interDefPos = new Vector2(useDefPos.X - interSize - 16f * scale, useDefPos.Y + 14f * scale);
        ArrangeChild(_interactButton, interDefPos, new Vector2(interSize, interSize), finalSize);

        var secSize = 46f * scale;
        var secDefPos = new Vector2(interDefPos.X - secSize - 14f * scale, interDefPos.Y + 12f * scale);
        ArrangeChild(_secButton, secDefPos, new Vector2(secSize, secSize), finalSize);

        var handSize = 44f * scale;
        var handDefPos = new Vector2(useDefPos.X + 4f * scale, useDefPos.Y - handSize - 16f * scale);
        ArrangeChild(_handButton, handDefPos, new Vector2(handSize, handSize), finalSize);

        var dropSize = 42f * scale;
        var dropDefPos = new Vector2(interDefPos.X - 2f * scale, interDefPos.Y - dropSize - 18f * scale);
        ArrangeChild(_dropButton, dropDefPos, new Vector2(dropSize, dropSize), finalSize);

        var altSize = 42f * scale;
        var altDefPos = new Vector2(secDefPos.X, secDefPos.Y - altSize - 16f * scale);
        ArrangeChild(_altButton, altDefPos, new Vector2(altSize, altSize), finalSize);

        var examSize = 42f * scale;
        var examDefPos = new Vector2(dropDefPos.X, dropDefPos.Y - examSize - 14f * scale);
        ArrangeChild(_examButton, examDefPos, new Vector2(examSize, examSize), finalSize);

        var pullSize = 42f * scale;
        var pullDefPos = new Vector2(altDefPos.X, altDefPos.Y - pullSize - 14f * scale);
        ArrangeChild(_pullButton, pullDefPos, new Vector2(pullSize, pullSize), finalSize);

        var bagSize = 44f * scale;
        var bagDefPos = new Vector2(handDefPos.X, handDefPos.Y - bagSize - 16f * scale);
        ArrangeChild(_bagButton, bagDefPos, new Vector2(bagSize, bagSize), finalSize);

        var throwSize = 42f * scale;
        var throwDefPos = new Vector2(examDefPos.X, examDefPos.Y - throwSize - 14f * scale);
        ArrangeChild(_throwButton, throwDefPos, new Vector2(throwSize, throwSize), finalSize);

        foreach (var btn in _allButtons)
        {
            if (btn.IsCustom)
            {
                var defSize = new Vector2(50f * scale, 50f * scale);
                var defPos = new Vector2(finalSize.X / 2f - 25f, finalSize.Y / 2f - 25f);
                ArrangeChild(btn, defPos, defSize, finalSize);
            }
        }

        var topBtnW = 44f * scale;
        var editBtnW = 48f * scale;
        var hideBtnW = 48f * scale;
        var topBtnH = 26f * scale;
        var topGap = 8f * scale;
        var topY = 4f * scale;
        var topTotalW = topBtnW + editBtnW + hideBtnW + topBtnW + topGap * 3f;
        var topStartX = (finalSize.X - topTotalW) / 2f;

        ArrangeChild(_escButton, new Vector2(topStartX, topY), new Vector2(topBtnW, topBtnH), finalSize);
        ArrangeChild(_editButton, new Vector2(topStartX + topBtnW + topGap, topY), new Vector2(editBtnW, topBtnH), finalSize);
        ArrangeChild(_hideButton, new Vector2(topStartX + topBtnW + editBtnW + topGap * 2f, topY), new Vector2(hideBtnW, topBtnH), finalSize);
        ArrangeChild(_keybButton, new Vector2(topStartX + topBtnW + editBtnW + hideBtnW + topGap * 3f, topY), new Vector2(topBtnW, topBtnH), finalSize);

        if (_editorBarContainer.Visible)
        {
            var barW = MathF.Min(finalSize.X - 120f, 750f);
            var barH = 50f;
            var barX = (finalSize.X - barW) / 2f;
            var barY = topY + topBtnH + 8f;
            _editorBarContainer.Arrange(new UIBox2(barX, barY, barX + barW, barY + barH));
        }

        if (_modalOverlay.Visible)
        {
            _modalOverlay.Arrange(new UIBox2(Vector2.Zero, finalSize));
            if (_dialogPanel.Visible)
            {
                var dialogW = MathF.Min(finalSize.X - 40f, 520f);
                var dialogH = MathF.Min(finalSize.Y - 30f, 320f);
                var dialogX = (finalSize.X - dialogW) / 2f;
                var dialogY = (finalSize.Y - dialogH) / 2f;
                _dialogPanel.Arrange(new UIBox2(dialogX, dialogY, dialogX + dialogW, dialogY + dialogH));
            }
            if (_serverPromptPanel.Visible)
            {
                var promptW = MathF.Min(finalSize.X - 40f, 500f);
                var promptH = MathF.Min(finalSize.Y - 30f, 230f);
                var promptX = (finalSize.X - promptW) / 2f;
                var promptY = (finalSize.Y - promptH) / 2f;
                _serverPromptPanel.Arrange(new UIBox2(promptX, promptY, promptX + promptW, promptY + promptH));
            }
        }

        return finalSize;
    }
}
