using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>How the map turns into the fight's own screen. The original only grows dark.</summary>
public enum EntranceKind { Original, Short, Full }

/// <summary>
/// Not in the original: after the third game (Saturn), whose faces slide past each other before the camera dives onto the
/// battlefield. Its times, taken from a film of it: faces about 1.3 s, view from above 1 s, dive 1 s, own troops 1 s; here all
/// of it is shorter, because the second game has many more fights.
/// </summary>
public partial class Entrance(MapScene scene, Func<IMapView> view) : Control
{
    public Entrance() : this(null!, null!) { }

    const float FaceSize = 300, FaceTop = 110, FaceEdge = 150;
    const float Slide = .2f, FlashTime = .1f;
    const int Ghosts = 3;

    readonly ColorRect _rush = new() { MouseFilter = MouseFilterEnum.Ignore };
    readonly ColorRect _flash = new() { MouseFilter = MouseFilterEnum.Ignore, Color = Colors.White with { A = 0 } };
    readonly Control _faces = new() { MouseFilter = MouseFilterEnum.Ignore };
    ShaderMaterial _blur = null!;
    bool _skip;

    public override void _Ready()
    {
        _blur = new ShaderMaterial { Shader = GD.Load<Shader>("res://look/rush.gdshader") };
        _rush.Material = _blur;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        foreach (var part in new Control[] { _rush, _faces, _flash })
        {
            part.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(part);
        }
        Visible = false;
    }

    /// <summary>Ends with a white screen, which <see cref="FightScreen"/> takes over; <see cref="Leave"/> then clears it away.</summary>
    public async Task Play(EntranceKind kind, Member attacker, Member defender)
    {
        var stage = view() as StageView;
        bool full = kind == EntranceKind.Full && stage != null;     // the Saturn's flat picture has no camera to fly
        float hold = full ? .5f : .3f, faces = 2 * Slide + hold;
        float dive = full ? faces - Slide : .1f, length = full ? dive + 1.35f : faces;
        _skip = false;
        scene.Casting = true;                               // neither HP nor cursor nor command range
        Visible = true;
        // the attacker ends on the left, where he stands in the fight as well
        var cards = new[] { Card(attacker), Card(defender) };
        var flight = stage == null ? null : full ? stage.Dive(Place(attacker), Place(defender)) : stage.Push(Place(attacker), Place(defender));
        for (float t = 0; t < length && !_skip && !Pace.Skipping; t += (float)GetProcessDeltaTime())
        {
            for (int side = 0; side < 2; side++)
                for (int ghost = 0; ghost < Ghosts; ghost++)
                    cards[side][ghost].Position = FaceAt(side, t - ghost * .022f, hold);
            _faces.Visible = t < faces;
            float at = Mathf.Clamp((t - dive) / (length - dive), 0, 1);
            _rush.Visible = false;
            if (flight != null)
            {
                float force = flight(at);
                _rush.Visible = force > .005f;
                _blur.SetShaderParameter("force", force);
            }
            _flash.Color = Colors.White with { A = Mathf.Clamp((t - length + FlashTime) / FlashTime, 0, 1) };
            await Pace.Frame(this);
        }
        _flash.Color = Colors.White;
    }

    /// <summary>The map is covered by the fight: everything as it was.</summary>
    public void Leave()
    {
        Visible = false;
        scene.Casting = false;
        foreach (var card in _faces.GetChildren())
            card.QueueFree();
        if (view() is StageView stage)
            stage.Focus(stage.Center, beyond: true);
    }

    static Vector2 Place(Member m) => new(m.X, m.Y);

    /// <summary>A face and two paler ones that trail behind it.</summary>
    Control[] Card(Member m)
    {
        var cards = new Control[Ghosts];
        for (int i = Ghosts - 1; i >= 0; i--)
        {
            cards[i] = new Control { Modulate = Colors.White with { A = i == 0 ? 1 : .4f / i }, MouseFilter = MouseFilterEnum.Ignore };
            Skin.AddPortrait(cards[i], TalkWindow.PictureOf(scene.Battle.Save.Scenario, m.Unit.Face << 8 | m.Unit.SmallFace), new Rect2(0, 0, FaceSize, FaceSize));
            _faces.AddChild(cards[i]);
        }
        return cards;
    }

    /// <summary>In from the far side, past the other face to its own place, and back out the same way.</summary>
    Vector2 FaceAt(int side, float t, float hold)
    {
        float outside = Size.X + 40, home = FaceEdge;
        float x = t < Slide ? Mathf.Lerp(outside, home, Ease(Mathf.Clamp(t / Slide, 0, 1), 2.2f))
            : t < Slide + hold ? home
            : Mathf.Lerp(home, outside, 1 - Ease(1 - Mathf.Clamp((t - Slide - hold) / Slide, 0, 1), 2.2f));
        return new Vector2(side == 0 ? x : Size.X - FaceSize - x, FaceTop);
        static float Ease(float at, float power) => 1 - Mathf.Pow(1 - at, power);
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || !(Pace.IsConfirm(e) || Pace.IsCancel(e)))
            return;
        GetViewport().SetInputAsHandled();
        _skip = true;
    }
}
