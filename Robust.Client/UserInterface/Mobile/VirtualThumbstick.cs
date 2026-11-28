using System;
using System.Collections.Generic;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Robust.Client.UserInterface.Mobile;

public sealed partial class VirtualThumbstick : Control
{
    [Dependency] private readonly IInputManager _inputManager = default!;

    public float Radius { get; set; } = 75f;
    public float KnobRadius { get; set; } = 32f;
    public float Deadzone { get; set; } = 10f;

    public Vector2 DefaultPosition { get; set; }
    public Vector2? CustomPosition { get; set; }
    public bool IsEditMode { get; set; }
    public event Action? OnPositionChanged;
    public event Action? OnStickSteering;

    public bool IsPressed => _isPressed;

    private bool _isPressed;
    private Vector2 _knobOffset = Vector2.Zero;
    private Vector2? _dragTouchOffset;
    private readonly HashSet<Keyboard.Key> _activeKeys = new();

    public VirtualThumbstick()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Stop;
        SetSize = new Vector2(Radius * 2f + 20f, Radius * 2f + 20f);
    }

    private long? _activeFingerId;

    public void OnTouchDown(long fingerId, Vector2 localPos)
    {
        if (IsEditMode)
            return;

        _activeFingerId = fingerId;
        _isPressed = true;
        var offset = localPos - (Size / 2f);
        UpdateStickOffset(offset);
    }

    public void OnTouchMove(long fingerId, Vector2 localPos)
    {
        if (IsEditMode || !_isPressed || _activeFingerId != fingerId)
            return;

        var offset = localPos - (Size / 2f);
        UpdateStickOffset(offset);
    }

    public void OnTouchUp(long fingerId)
    {
        if (_activeFingerId == fingerId)
        {
            ReleaseStick();
        }
    }

    public void ReleaseStick()
    {
        if (!_isPressed)
            return;

        _activeFingerId = null;
        _isPressed = false;
        _knobOffset = Vector2.Zero;
        if (UserInterfaceManager.ControlFocused == this)
            UserInterfaceManager.ControlFocused = null;
        ReleaseAllKeys();
    }

    protected internal override bool HasPoint(Vector2 point)
    {
        var center = Size / 2f;
        var distSq = (point - center).LengthSquared();
        var touchRadius = Radius + 25f;
        return distSq <= touchRadius * touchRadius;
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
            _dragTouchOffset = args.RelativePosition;
            args.Handle();
            return;
        }

        if (_activeFingerId != null)
        {
            args.Handle();
            return;
        }

        _isPressed = true;
        var offset = args.RelativePosition - (Size / 2f);
        UpdateStickOffset(offset);
        args.Handle();
    }

    protected internal override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (IsEditMode && _dragTouchOffset != null)
        {
            var parentGlobal = Parent?.GlobalPosition ?? Vector2.Zero;
            var currentGlobal = GlobalPosition + args.RelativePosition;
            var newGlobal = currentGlobal - _dragTouchOffset.Value;
            var newLocal = newGlobal - parentGlobal;
            CustomPosition = newLocal;
            Arrange(new UIBox2(newLocal, newLocal + Size));
            OnPositionChanged?.Invoke();
            return;
        }

        if (_activeFingerId != null || !_isPressed || IsEditMode)
            return;

        var offset = args.RelativePosition - (Size / 2f);
        UpdateStickOffset(offset);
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

            if (_dragTouchOffset != null)
            {
                _dragTouchOffset = null;
                OnPositionChanged?.Invoke();
            }
            args.Handle();
            return;
        }

        if (_activeFingerId != null)
        {
            args.Handle();
            return;
        }

        if (!_isPressed)
            return;

        ReleaseStick();
        args.Handle();
    }

    private void UpdateStickOffset(Vector2 rawOffset)
    {
        var dist = rawOffset.Length();
        if (dist < 0.0001f)
        {
            _knobOffset = Vector2.Zero;
            UpdateMovementKeys(Vector2.Zero, 0f);
            return;
        }

        var dir = rawOffset / dist;
        _knobOffset = dir * MathF.Min(dist, Radius);

        if (dist >= Deadzone)
        {
            OnStickSteering?.Invoke();
        }

        UpdateMovementKeys(dir, dist);
    }

    private void UpdateMovementKeys(Vector2 dir, float dist)
    {
        var newKeys = new HashSet<Keyboard.Key>();

        if (dist >= Deadzone)
        {
            const float threshold = 0.35f;

            if (dir.Y < -threshold)
                newKeys.Add(Keyboard.Key.W);
            else if (dir.Y > threshold)
                newKeys.Add(Keyboard.Key.S);

            if (dir.X > threshold)
                newKeys.Add(Keyboard.Key.D);
            else if (dir.X < -threshold)
                newKeys.Add(Keyboard.Key.A);
        }

        foreach (var key in _activeKeys)
        {
            if (!newKeys.Contains(key))
            {
                _inputManager.KeyUp(new KeyEventArgs(key, false, false, false, false, false, 0));
            }
        }

        foreach (var key in newKeys)
        {
            if (!_activeKeys.Contains(key))
            {
                _inputManager.KeyDown(new KeyEventArgs(key, false, false, false, false, false, 0));
            }
        }

        _activeKeys.Clear();
        _activeKeys.UnionWith(newKeys);
    }

    private void ReleaseAllKeys()
    {
        foreach (var key in _activeKeys)
        {
            _inputManager.KeyUp(new KeyEventArgs(key, false, false, false, false, false, 0));
        }
        _activeKeys.Clear();
    }

    protected internal override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var s = UIScale;
        var pixelSize = (Vector2)PixelSize;
        var center = pixelSize / 2f;
        var radius = Radius * s;
        var knobRadius = KnobRadius * s;
        var knobOffset = _knobOffset * s;

        handle.DrawCircle(center, radius, new Color(15, 15, 15, 150), true);
        var baseBorder = IsEditMode ? new Color(255, 215, 0, 240) : new Color(240, 240, 240, 200);
        handle.DrawCircle(center, radius, baseBorder, false);

        handle.DrawCircle(center, radius * 0.55f, new Color(255, 255, 255, 25), false);

        var wActive = _activeKeys.Contains(Keyboard.Key.W);
        var sActive = _activeKeys.Contains(Keyboard.Key.S);
        var aActive = _activeKeys.Contains(Keyboard.Key.A);
        var dActive = _activeKeys.Contains(Keyboard.Key.D);

        var activeColor = new Color(255, 225, 60, 255);
        var inactiveColor = new Color(255, 255, 255, 140);

        var dotRadius = radius - 10f * s;
        handle.DrawCircle(center + new Vector2(0, -dotRadius), (wActive ? 6.5f : 4f) * s, wActive ? activeColor : inactiveColor, true);
        handle.DrawCircle(center + new Vector2(0, dotRadius), (sActive ? 6.5f : 4f) * s, sActive ? activeColor : inactiveColor, true);
        handle.DrawCircle(center + new Vector2(-dotRadius, 0), (aActive ? 6.5f : 4f) * s, aActive ? activeColor : inactiveColor, true);
        handle.DrawCircle(center + new Vector2(dotRadius, 0), (dActive ? 6.5f : 4f) * s, dActive ? activeColor : inactiveColor, true);

        var diagOffset = dotRadius * 0.7071f;
        var wdActive = wActive && dActive;
        var waActive = wActive && aActive;
        var sdActive = sActive && dActive;
        var saActive = sActive && aActive;

        handle.DrawCircle(center + new Vector2(diagOffset, -diagOffset), (wdActive ? 6.5f : 3f) * s, wdActive ? activeColor : inactiveColor, true);
        handle.DrawCircle(center + new Vector2(-diagOffset, -diagOffset), (waActive ? 6.5f : 3f) * s, waActive ? activeColor : inactiveColor, true);
        handle.DrawCircle(center + new Vector2(diagOffset, diagOffset), (sdActive ? 6.5f : 3f) * s, sdActive ? activeColor : inactiveColor, true);
        handle.DrawCircle(center + new Vector2(-diagOffset, diagOffset), (saActive ? 6.5f : 3f) * s, saActive ? activeColor : inactiveColor, true);

        handle.DrawCircle(center, 5f * s, new Color(255, 255, 255, 90), true);

        if (_isPressed && knobOffset.LengthSquared() > 9f * s * s)
        {
            handle.DrawLine(center, center + knobOffset, new Color(255, 255, 255, 140));
        }

        var knobCenter = center + knobOffset;
        var knobBg = _isPressed
            ? new Color(255, 255, 255, 235)
            : new Color(210, 210, 210, 185);

        var knobBorder = Color.White;

        handle.DrawCircle(knobCenter, knobRadius, knobBg, true);
        handle.DrawCircle(knobCenter, knobRadius, knobBorder, false);
        handle.DrawCircle(knobCenter, 6f * s, new Color(30, 30, 30, 220), true);

        if (IsEditMode)
        {
            var box = UIBox2.FromDimensions(Vector2.Zero, pixelSize);
            handle.DrawRect(box, new Color(255, 215, 0, 150), false);
        }
    }
}
