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

    private readonly Label _label;
    private bool _isPressed;
    private Vector2? _dragTouchOffset;
    private Vector2 _pressStartGlobal;
    private bool _hasDragged;
    private static bool _keyboardActive;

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

    private long? _activeFingerId;

    public void OnTouchDown(long fingerId)
    {
        if (IsEditMode)
            return;

        _activeFingerId = fingerId;
        if (IsToggle)
        {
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

    public void OnTouchUp(long fingerId)
    {
        if (IsEditMode || IsToggle)
            return;

        if (_activeFingerId == fingerId || _isPressed)
        {
            _activeFingerId = null;
            if (_isPressed)
            {
                _isPressed = false;
                ExecuteUp();
                OnReleased?.Invoke();
            }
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

        if (IsToggle)
        {
            IsToggled = !IsToggled;
            _isPressed = IsToggled;
            if (IsToggled)
                ExecuteDown();
            else
                ExecuteUp();
            OnPressed?.Invoke();
            args.Handle();
            return;
        }

        _isPressed = true;
        ExecuteDown();
        OnPressed?.Invoke();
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

        if (IsToggle)
        {
            args.Handle();
            return;
        }

        if (!_isPressed)
            return;

        _isPressed = false;
        ExecuteUp();
        OnReleased?.Invoke();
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
        if (SpecialAction == PojavSpecialAction.KeyboardToggle)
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
        var center = pixelSize / 2f;
        var radius = MathF.Min(pixelSize.X, pixelSize.Y) / 2f - 1.5f * s;
        if (radius <= 0f)
            return;
        var active = _isPressed || IsToggled;

        var bg = active
            ? new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.78f)
            : new Color(18, 22, 32, 0.72f);

        var border = IsEditMode
            ? new Color(255, 215, 0, 240)
            : (active ? Color.White : new Color(AccentColor.R, AccentColor.G, AccentColor.B, 0.65f));

        var drawRadius = active ? MathF.Max(1f, radius - 1f * s) : radius;

        handle.DrawCircle(center, drawRadius, bg, true);
        handle.DrawCircle(center, drawRadius, border, false);

        if (active)
        {
            handle.DrawCircle(center, drawRadius * 0.75f, new Color(255, 255, 255, 40), false);
        }

        if (IsToggle && IsToggled)
        {
            var badgePos = center + new Vector2(radius * 0.6f, -radius * 0.6f);
            handle.DrawCircle(badgePos, 4f * s, Color.White, true);
            handle.DrawCircle(badgePos, 2.5f * s, new Color(46, 204, 113), true);
        }

        if (IsEditMode)
        {
            var box = UIBox2.FromDimensions(Vector2.Zero, pixelSize);
            handle.DrawRect(box, new Color(255, 215, 0, 140), false);
        }
    }
}
