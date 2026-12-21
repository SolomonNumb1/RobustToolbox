using System;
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

    public float Radius { get; set; } = 64f;
    public float KnobRadius { get; set; } = 28f;
    public float Deadzone { get; set; } = 9f;
    public bool FloatingMode { get; set; } = true;

    public Vector2 DefaultPosition { get; set; }
    public Vector2? CustomPosition { get; set; }
    public bool IsEditMode { get; set; }
    public event Action? OnPositionChanged;
    public event Action? OnStickSteering;

    public bool IsPressed => _isPressed;

    private bool _isPressed;
    private Vector2 _activeOriginOffset = Vector2.Zero;
    private Vector2 _knobOffset = Vector2.Zero;
    private Vector2? _dragTouchOffset;
    private long? _activeFingerId;

    private bool _wDown;
    private bool _sDown;
    private bool _aDown;
    private bool _dDown;

    public VirtualThumbstick()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Stop;
        SetSize = new Vector2(Radius * 2f + 20f, Radius * 2f + 20f);
    }

    public void OnTouchDown(long fingerId, Vector2 localPos, bool anchorAtTouch = false)
    {
        if (IsEditMode)
            return;

        _activeFingerId = fingerId;
        _isPressed = true;

        if (FloatingMode && anchorAtTouch)
        {
            _activeOriginOffset = ClampOriginOffset(localPos - (Size / 2f));
            _knobOffset = Vector2.Zero;
            UpdateMovementKeys(Vector2.Zero, 0f);
            return;
        }

        _activeOriginOffset = Vector2.Zero;
        UpdateStickFromLocalPos(localPos);
    }

    public void OnTouchMove(long fingerId, Vector2 localPos)
    {
        if (IsEditMode || !_isPressed || _activeFingerId != fingerId)
            return;

        UpdateStickFromLocalPos(localPos);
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
        var wasPressed = _isPressed;
        _activeFingerId = null;
        _isPressed = false;
        _activeOriginOffset = Vector2.Zero;
        _knobOffset = Vector2.Zero;
        if (UserInterfaceManager.ControlFocused == this)
            UserInterfaceManager.ControlFocused = null;
        if (wasPressed)
            ReleaseAllKeys();
    }

    protected internal override bool HasPoint(Vector2 point)
    {
        var center = Size / 2f;
        var distSq = (point - center).LengthSquared();
        var touchRadius = Radius + 22f;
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
        _activeOriginOffset = Vector2.Zero;
        UpdateStickFromLocalPos(args.RelativePosition);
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

        UpdateStickFromLocalPos(args.RelativePosition);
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

    private Vector2 ClampOriginOffset(Vector2 desiredOffset)
    {
        if (Parent == null)
            return desiredOffset;

        var parentSize = Parent.Size;
        var baseCenter = GlobalPosition + Size / 2f;
        var margin = Radius * 0.55f;
        var minX = margin - baseCenter.X;
        var maxX = MathF.Max(minX, parentSize.X * 0.45f - baseCenter.X);
        var minY = parentSize.Y * 0.25f - baseCenter.Y;
        var maxY = MathF.Max(minY, parentSize.Y - margin - baseCenter.Y);
        return new Vector2(Math.Clamp(desiredOffset.X, minX, maxX), Math.Clamp(desiredOffset.Y, minY, maxY));
    }

    private void UpdateStickFromLocalPos(Vector2 localPos)
    {
        var origin = (Size / 2f) + _activeOriginOffset;
        var rawOffset = localPos - origin;
        var dist = rawOffset.Length();

        // Elastic follow keeps quick direction reversals crisp when floating stick is enabled.
        if (FloatingMode && dist > Radius && dist > 0.0001f)
        {
            var dir = rawOffset / dist;
            var desiredOrigin = _activeOriginOffset + dir * (dist - Radius);
            _activeOriginOffset = ClampOriginOffset(desiredOrigin);
            origin = (Size / 2f) + _activeOriginOffset;
            rawOffset = localPos - origin;
            dist = rawOffset.Length();
        }

        UpdateStickOffset(rawOffset);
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
        bool w = false, s = false, a = false, d = false;
        if (dist >= Deadzone)
        {
            const float threshold = 0.35f;
            if (dir.Y < -threshold) w = true;
            else if (dir.Y > threshold) s = true;

            if (dir.X > threshold) d = true;
            else if (dir.X < -threshold) a = true;
        }

        SyncKey(Keyboard.Key.W, ref _wDown, w);
        SyncKey(Keyboard.Key.S, ref _sDown, s);
        SyncKey(Keyboard.Key.A, ref _aDown, a);
        SyncKey(Keyboard.Key.D, ref _dDown, d);
    }

    private void SyncKey(Keyboard.Key key, ref bool currentState, bool targetState)
    {
        if (currentState == targetState)
            return;

        currentState = targetState;
        if (targetState)
            _inputManager.KeyDown(new KeyEventArgs(key, false, false, false, false, false, 0));
        else
            _inputManager.KeyUp(new KeyEventArgs(key, false, false, false, false, false, 0));
    }

    private void ReleaseAllKeys()
    {
        SyncKey(Keyboard.Key.W, ref _wDown, false);
        SyncKey(Keyboard.Key.S, ref _sDown, false);
        SyncKey(Keyboard.Key.A, ref _aDown, false);
        SyncKey(Keyboard.Key.D, ref _dDown, false);
    }

    protected internal override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var s = UIScale;
        var pixelSize = (Vector2)PixelSize;
        var center = (pixelSize / 2f) + (_activeOriginOffset * s);
        var radius = Radius * s;
        var knobRadius = KnobRadius * s;
        var knobOffset = _knobOffset * s;

        var baseBg = new Color(14f / 255f, 18f / 255f, 26f / 255f, _isPressed ? 0.56f : 0.38f);
        var baseBorder = IsEditMode
            ? new Color(1f, 0.84f, 0.2f, 0.92f)
            : (_isPressed
                ? new Color(0.32f, 0.84f, 1f, 0.78f)
                : new Color(0.85f, 0.90f, 0.98f, 0.34f));

        handle.DrawCircle(center, radius, baseBg, true);
        handle.DrawCircle(center, radius, baseBorder, false);
        handle.DrawCircle(center, Deadzone * s, new Color(1f, 1f, 1f, _isPressed ? 0.22f : 0.12f), false);

        var ringDotR = radius - 9f * s;
        var activeColor = new Color(0.32f, 0.88f, 1f, 0.95f);
        var inactiveColor = new Color(0.88f, 0.92f, 0.98f, _isPressed ? 0.42f : 0.24f);

        handle.DrawCircle(center + new Vector2(0, -ringDotR), (_wDown ? 4.8f : 2.6f) * s, _wDown ? activeColor : inactiveColor, true);
        handle.DrawCircle(center + new Vector2(0, ringDotR), (_sDown ? 4.8f : 2.6f) * s, _sDown ? activeColor : inactiveColor, true);
        handle.DrawCircle(center + new Vector2(-ringDotR, 0), (_aDown ? 4.8f : 2.6f) * s, _aDown ? activeColor : inactiveColor, true);
        handle.DrawCircle(center + new Vector2(ringDotR, 0), (_dDown ? 4.8f : 2.6f) * s, _dDown ? activeColor : inactiveColor, true);

        if (_isPressed && knobOffset.LengthSquared() > 9f * s * s)
        {
            handle.DrawLine(center, center + knobOffset, new Color(0.38f, 0.88f, 1f, 0.52f));
        }

        var knobCenter = center + knobOffset;
        var knobBg = _isPressed
            ? new Color(0.18f, 0.28f, 0.38f, 0.84f)
            : new Color(26f / 255f, 34f / 255f, 48f / 255f, 0.70f);
        var knobBorder = _isPressed
            ? new Color(0.45f, 0.92f, 1f, 0.95f)
            : new Color(0.88f, 0.92f, 0.98f, 0.52f);

        handle.DrawCircle(knobCenter, knobRadius, knobBg, true);
        handle.DrawCircle(knobCenter, knobRadius, knobBorder, false);
        handle.DrawCircle(knobCenter, 4.5f * s, _isPressed ? activeColor : new Color(0.92f, 0.95f, 1f, 0.60f), true);

        if (IsEditMode)
        {
            var box = UIBox2.FromDimensions(Vector2.Zero, pixelSize);
            handle.DrawRect(box, new Color(1f, 0.84f, 0.2f, 0.55f), false);
        }
    }
}
