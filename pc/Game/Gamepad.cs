using Godot;

namespace Langrisser.Game;

/// <summary>
/// Makes keys out of a gamepad's buttons, so that every screen understands it: A confirms, B takes back, X shows how far
/// somebody walks or explains, Y shows where enemies strike, the right shoulder goes to the next unit, the right trigger
/// hurries on, Start opens the menu, Back changes the view. The left stick is a second cross, the right one moves the map.
/// It also repeats the directions that are held, of pad and keyboard alike: a line every ten pictures as in the original
/// (0x0603EB94), whatever the computer's own keyboard settings are. Only the first pause is two pictures longer, so that a
/// short push does not go two lines.
/// </summary>
public partial class Gamepad(Func<bool> onMap) : Node
{
    public Gamepad() : this(() => false) { }

    const float Pressed = .55f, Released = .4f, Idle = .2f;
    const double Between = 10 * Pace.Picture, Before = Between + 2 * Pace.Picture;
    /// <summary>Events of this device come from here.</summary>
    const int Own = 77;

    static readonly Dictionary<JoyButton, Key> Buttons = new()
    {
        [JoyButton.A] = Key.Space, [JoyButton.B] = Key.X, [JoyButton.X] = Key.C, [JoyButton.Y] = Key.T,
        [JoyButton.RightShoulder] = Key.N, [JoyButton.Back] = Key.Tab,
        [JoyButton.DpadUp] = Key.Up, [JoyButton.DpadDown] = Key.Down, [JoyButton.DpadLeft] = Key.Left, [JoyButton.DpadRight] = Key.Right,
    };

    /// <summary>What is held, by the button or stick that holds it.</summary>
    readonly Dictionary<(int Device, string Source), Key> _held = [];
    Key? _repeats;
    double _wait;

    /// <summary>Where the right stick points.</summary>
    public static Vector2 Look { get; private set; }

    public override void _Ready() => Input.JoyConnectionChanged += Changed;
    public override void _ExitTree() => Input.JoyConnectionChanged -= Changed;

    /// <summary>A pad that is pulled out must not leave keys held.</summary>
    void Changed(long device, bool connected)
    {
        if (connected)
            return;
        Look = Vector2.Zero;
        foreach (var source in _held.Keys.Where(k => k.Device == device).ToList())
            Hold(source, null);
    }

    public override void _Input(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Device: not Own, Keycode: Key.Up or Key.Down or Key.Left or Key.Right or Key.W or Key.A or Key.S or Key.D } k:
                if (k.Echo)
                    GetViewport().SetInputAsHandled();
                else if (k.Pressed)
                    (_repeats, _wait) = (k.Keycode, Before);
                else if (_repeats == k.Keycode)
                    _repeats = null;
                break;
            case InputEventJoypadButton b:
                GetViewport().SetInputAsHandled();
                if (b.ButtonIndex == JoyButton.Start)
                    Hold((b.Device, "start"), !b.Pressed ? null : onMap() ? Key.M : Key.Enter);
                else if (Buttons.TryGetValue(b.ButtonIndex, out var key))
                    Hold((b.Device, $"{b.ButtonIndex}"), b.Pressed ? key : null);
                break;
            case InputEventJoypadMotion m:
                GetViewport().SetInputAsHandled();
                float strength = Math.Abs(m.AxisValue) < Idle ? 0 : m.AxisValue;
                switch (m.Axis)
                {
                    case JoyAxis.LeftX: Lean(m, Key.Left, Key.Right); break;
                    case JoyAxis.LeftY: Lean(m, Key.Up, Key.Down); break;
                    case JoyAxis.TriggerRight: Lean(m, null, Key.Ctrl); break;
                    case JoyAxis.RightX: Look = Look with { X = strength }; break;
                    case JoyAxis.RightY: Look = Look with { Y = strength }; break;
                }
                break;
        }
    }

    void Lean(InputEventJoypadMotion m, Key? less, Key? more)
    {
        var source = (m.Device, $"{m.Axis}");
        float limit = _held.ContainsKey(source) ? Released : Pressed;
        Hold(source, m.AxisValue > limit ? more : m.AxisValue < -limit ? less : null);
    }

    void Hold((int, string) source, Key? key)
    {
        if (_held.TryGetValue(source, out var old))
        {
            if (old == key)
                return;
            _held.Remove(source);
            if (!_held.ContainsValue(old))
                Send(old, false);
            if (_repeats == old)
                _repeats = null;
        }
        if (key is not { } now)
            return;
        bool already = _held.ContainsValue(now);
        _held[source] = now;
        if (already)
            return;
        Send(now, true);
        if (now is Key.Up or Key.Down or Key.Left or Key.Right)
            (_repeats, _wait) = (now, Before);
    }

    public override void _Process(double delta)
    {
        if (_repeats is not { } key || !Pace.Due(Before - (_wait -= delta), Before))
            return;
        _wait += Between;
        Send(key, true, echo: true);
    }

    static void Send(Key key, bool pressed, bool echo = false) =>
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed, Echo = echo, Device = Own });
}
