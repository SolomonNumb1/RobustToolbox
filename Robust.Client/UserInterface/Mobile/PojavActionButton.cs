using System;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Robust.Client.UserInterface.Mobile;

public enum PojavSpecialAction
{
    None,
    Primary,
    Secondary,
    KeyboardToggle,
    Throw,
    ChatAndKeyboard,
    Custom
}

public sealed partial class PojavActionButton : Control
{
    [Dependency] private readonly IInputManager _inputManager = default!;
    [Dependency] private readonly IClyde _clyde = default!;

    public string Id { get; set; } = string.Empty;
    public Vector2 DefaultPosition { get; set; }
    public Vector2? CustomPosition { get; set; }
    public float? CustomSize { get; set; }
    public bool IsCustom { get; set; }
    public bool IsEditMode { get; set; }
    public bool IsPill { get; set; }
    public float IdleDimMultiplier { get; set; } = 1.0f;
    public event Action? OnPositionChanged;
    public event Action<PojavActionButton>? OnConfigureRequested;

    public string Text
    {
        get => _label.Text ?? string.Empty;
        set => _label.Text = value;
    }

    public Color AccentColor { get; set; } = new Color(210, 210, 210);
    public bool IsToggle { get; set; }
    public bool IsToggled { get; set; }

    public Keyboard.Key? ActionKey { get; set; }
    public PojavSpecialAction SpecialAction { get; set; } = PojavSpecialAction.None;
    public Action? OnPressed { get; set; }
    public Action? OnReleased { get; set; }

    private const long HoldToggleThresholdMs = 260;

    private readonly Label _label;
    private bool _isPressed;
    private Vector2? _dragTouchOffset;
    private Vector2 _pressStartGlobal;
    private bool _hasDragged;
    private long? _activeFingerId;
    private long _togglePressStartMs;
    private bool _wasToggledAtPressStart;
    private static bool _keyboardActive;

    public void ResetToggle()
    {
        if (IsToggle && IsToggled)
        {
            IsToggled = false;
            _isPressed = false;
            ExecuteUp();
            OnReleased?.Invoke();
        }
    }

    public PojavActionButton(string text, Keyboard.Key? actionKey = null, PojavSpecialAction special = PojavSpecialAction.None, string id = "", bool isCustom = false)
    {
        IoCManager.InjectDependencies(this);

        Id = string.IsNullOrEmpty(id) ? text.ToLowerInvariant() : id;
        ActionKey = actionKey;
        SpecialAction = special;
        IsCustom = isCustom;
        MouseFilter = MouseFilterMode.Stop;

        _label = new Label
        {
            Text = text,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            Align = Label.AlignMode.Center,
            VAlign = Label.VAlignMode.Center,
            FontColorOverride = Color.White,
            MouseFilter = MouseFilterMode.Ignore
        };
        AddChild(_label);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _label.Measure(availableSize);
        return base.MeasureOverride(availableSize);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _label.Measure(finalSize);
        _label.Arrange(new UIBox2(Vector2.Zero, finalSize));
        return finalSize;
    }

    public void OnTouchDown(long fingerId)
    {
        if (IsEditMode)
            return;

        _activeFingerId = fingerId;
        HandlePressDown();
    }

    public void OnTouchUp(long fingerId)
    {
        if (IsEditMode)
            return;

        if (_activeFingerId == fingerId || _isPressed)
        {
            _activeFingerId = null;
            HandlePressUp();
        }
    }

    private void HandlePressDown()
    {
        if (IsToggle)
        {
            _togglePressStartMs = Environment.TickCount64;
            _wasToggledAtPressStart = IsToggled;
            IsToggled = !IsToggled;
            _isPressed = IsToggled;
            if (IsToggled)
                ExecuteDown();
            else
                ExecuteUp();
            OnPressed?.Invoke();
            return;
        }

        _isPressed = true;
        ExecuteDown();
        OnPressed?.Invoke();
    }

    private void HandlePressUp()
    {
        if (IsToggle)
        {
            // Smart Hold-vs-Tap: holding a modifier button >= 260ms acts as a momentary Shift/Ctrl/Alt hold;
            // short tapping latches it ON until next world click or another tap.
            if (IsToggled && !_wasToggledAtPressStart && Environment.TickCount64 - _togglePressStartMs >= HoldToggleThresholdMs)
            {
                ResetToggle();
            }
            return;
        }

        if (_isPressed)
        {
            _isPressed = false;
            ExecuteUp();
            OnReleased?.Invoke();
        }
    }

    public void Release()
    {
        _activeFingerId = null;
        if (_isPressed && !IsToggle)
        {
            _isPressed = false;
            ExecuteUp();
            OnReleased?.Invoke();
        }
    }

    protected internal override bool HasPoint(Vector2 point)
    {
        const float slop = 4f;
        var size = Size;
        return point.X >= -slop && point.X <= size.X + slop && point.Y >= -slop && point.Y <= size.Y + slop;
    }

    protected internal override void ControlFocusExited()
    {
        base.ControlFocusExited();
        if (IsEditMode)
        {
            _dragTouchOffset = null;
        }
    }

    protected internal override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        if (IsEditMode)
        {
            UserInterfaceManager.ControlFocused = this;
            _pressStartGlobal = GlobalPosition + args.RelativePosition;
            _dragTouchOffset = args.RelativePosition;
            _hasDragged = false;
            args.Handle();
            return;
        }

        if (_activeFingerId != null)
        {
            args.Handle();
            return;
        }

        HandlePressDown();
        args.Handle();
    }

    protected internal override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (IsEditMode && _dragTouchOffset != null)
        {
            var currentGlobal = GlobalPosition + args.RelativePosition;
            var delta = currentGlobal - _pressStartGlobal;
            if (delta.LengthSquared() > 36f)
            {
                _hasDragged = true;
            }

            var parentGlobal = Parent?.GlobalPosition ?? Vector2.Zero;
            var newGlobal = currentGlobal - _dragTouchOffset.Value;
            var newLocal = newGlobal - parentGlobal;
            CustomPosition = newLocal;
            Arrange(new UIBox2(newLocal, newLocal + Size));
            OnPositionChanged?.Invoke();
        }
    }

    protected internal override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        if (IsEditMode)
        {
            if (UserInterfaceManager.ControlFocused == this)
                UserInterfaceManager.ControlFocused = null;

            var wasDragged = _hasDragged;
            _dragTouchOffset = null;
            OnPositionChanged?.Invoke();

            if (!wasDragged)
            {
                OnConfigureRequested?.Invoke(this);
            }

            args.Handle();
            return;
        }

        if (_activeFingerId != null)
        {
            args.Handle();
            return;
        }

        HandlePressUp();
        args.Handle();
    }

    private void ExecuteDown()
    {
        if (SpecialAction == PojavSpecialAction.KeyboardToggle)
        {
            _keyboardActive = !_keyboardActive;
            if (_keyboardActive)
                _clyde.MainWindow?.TextInputStart();
            else
                _clyde.MainWindow?.TextInputStop();
            return;
        }

        if (SpecialAction == PojavSpecialAction.ChatAndKeyboard)
        {
            if (ActionKey.HasValue)
            {
                _inputManager.KeyDown(new KeyEventArgs(ActionKey.Value, false, false, false, false, false, 0));
                _inputManager.KeyUp(new KeyEventArgs(ActionKey.Value, false, false, false, false, false, 0));
            }
            _keyboardActive = true;
            _clyde.MainWindow?.TextInputStart();
            return;
        }

        if (SpecialAction == PojavSpecialAction.Secondary)
        {
            MobileControlsOverlay.IsSecondaryActive = true;
            return;
        }

        if (SpecialAction == PojavSpecialAction.Throw)
        {
            _inputManager.KeyDown(new KeyEventArgs(Keyboard.Key.Control, false, false, false, false, false, 0));
            _inputManager.KeyDown(new KeyEventArgs(Keyboard.Key.Q, false, false, false, false, false, 0));
            return;
        }

        if (ActionKey.HasValue)
        {
            _inputManager.KeyDown(new KeyEventArgs(ActionKey.Value, false, false, false, false, false, 0));
        }
    }

    private void ExecuteUp()
    {
        if (SpecialAction == PojavSpecialAction.KeyboardToggle || SpecialAction == PojavSpecialAction.ChatAndKeyboard)
            return;

        if (SpecialAction == PojavSpecialAction.Secondary)
        {
            MobileControlsOverlay.IsSecondaryActive = false;
            return;
        }

        if (SpecialAction == PojavSpecialAction.Throw)
        {
            _inputManager.KeyUp(new KeyEventArgs(Keyboard.Key.Q, false, false, false, false, false, 0));
            _inputManager.KeyUp(new KeyEventArgs(Keyboard.Key.Control, false, false, false, false, false, 0));
            return;
        }

        if (ActionKey.HasValue)
        {
            _inputManager.KeyUp(new KeyEventArgs(ActionKey.Value, false, false, false, false, false, 0));
        }
    }

    protected internal override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var s = UIScale;
        var pixelSize = (Vector2)PixelSize;
        if (pixelSize.X <= 2f || pixelSize.Y <= 2f)
            return;

        var active = _isPressed || IsToggled;
        var dim = active ? 1.0f : IdleDimMultiplier;

        var bg = active
            ? new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.72f)
            : new Color(14f / 255f, 18f / 255f, 26f / 255f, 0.66f * dim);

        var border = IsEditMode
            ? new Color(1f, 0.84f, 0.2f, 0.94f)
            : (active
                ? new Color(1f, 1f, 1f, 0.95f)
                : new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.72f * dim));

        _label.FontColorOverride = active ? Color.White : new Color(0.95f, 0.97f, 1f, 0.95f * dim);

        if (IsPill)
        {
            DrawPill(handle, pixelSize, s, bg, border, active);
            return;
        }

        var center = pixelSize / 2f;
        var radius = MathF.Min(pixelSize.X, pixelSize.Y) / 2f - 1.5f * s;
        if (radius <= 0f)
            return;

        var drawRadius = active ? MathF.Max(1f, radius - 1.5f * s) : radius;

        handle.DrawCircle(center, drawRadius, bg, true);
        handle.DrawCircle(center, drawRadius, border, false);

        if (!active && drawRadius > 4f * s)
        {
            handle.DrawCircle(center, drawRadius - 1.2f * s, new Color(1f, 1f, 1f, 0.08f * dim), false);
        }
        else if (active)
        {
            handle.DrawCircle(center, drawRadius * 0.76f, new Color(1f, 1f, 1f, 0.20f), false);
        }

        if (IsToggle)
        {
            var badgePos = center + new Vector2(radius * 0.58f, -radius * 0.58f);
            if (IsToggled)
            {
                handle.DrawCircle(badgePos, 4.2f * s, Color.White, true);
                handle.DrawCircle(badgePos, 2.7f * s, new Color(46f / 255f, 204f / 255f, 113f / 255f, 1f), true);
            }
            else
            {
                handle.DrawCircle(badgePos, 2.5f * s, new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.55f * dim), true);
            }
        }

        if (IsEditMode)
        {
            var box = UIBox2.FromDimensions(Vector2.Zero, pixelSize);
            handle.DrawRect(box, new Color(1f, 0.84f, 0.2f, 0.55f), false);
        }
    }

    private void DrawPill(DrawingHandleScreen handle, Vector2 pixelSize, float s, Color bg, Color border, bool active)
    {
        var pad = 1f * s;
        var box = new UIBox2(pad, pad, pixelSize.X - pad, pixelSize.Y - pad);
        handle.DrawRect(box, bg, true);
        handle.DrawRect(box, border, false);

        var accentLineH = MathF.Max(1.5f, 2f * s);
        var lineColor = active
            ? Color.White
            : new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.78f * IdleDimMultiplier);
        handle.DrawRect(new UIBox2(pad + 1f * s, pad + 1f * s, pixelSize.X - pad - 1f * s, pad + 1f * s + accentLineH), lineColor, true);
    }
}
