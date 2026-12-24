using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Not in the original: after the third game (Saturn), whose faces slide past each other before the camera dives onto the
/// battlefield. Its times, taken from a film of it: faces about 1.3 s, view from above 1 s, dive 1 s, own troops 1 s; here all
/// of it is shorter, because the second game has many more fights. There the map becomes the fight's ground; here the flight
/// goes over into the fight's picture.
/// </summary>
public partial class Entrance(MapScene scene, Func<IMapView> view) : Control
{
    public Entrance() : this(null!, null!) { }

    const float FaceSize = 300, FaceTop = 110, FaceEdge = 150;
    const float Slide = .2f;
    const int Ghosts = 3;

    readonly ColorRect _rush = new() { MouseFilter = MouseFilterEnum.Ignore };
    readonly Control _faces = new() { MouseFilter = MouseFilterEnum.Ignore };
    ShaderMaterial _blur = null!;
    bool _skip;

    public override void _Ready()
    {
        _blur = new ShaderMaterial { Shader = GD.Load<Shader>("res://look/rush.gdshader") };
        _rush.Material = _blur;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        foreach (var part in new Control[] { _rush, _faces })
        {
            part.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(part);
        }
        Visible = false;
    }

    /// <summary>The last seconds of the flight are seen together with the fight, whose ground appears before the map's.</summary>
    public const float Shared = .55f;
    const float Hold = .5f, Faces = 2 * Slide + Hold, DiveFrom = Faces - Slide, DiveTime = 1.95f;

    /// <summary>
    /// Comes back when the fight has to appear; the flight goes on beneath it until <see cref="Leave"/>. False: a button
    /// has ended it.
    /// </summary>
    public async Task<bool> Play(Member attacker, Member defender)
    {
        _skip = _left = false;
        scene.Casting = true;                               // neither HP nor cursor nor command range
        Visible = true;
        // the attacker ends on the left, where he stands in the fight as well
        var cards = new[] { Card(attacker), Card(defender) };
        var flight = (view() as StageView)?.Dive(Place(attacker), Place(defender));     // the Saturn's flat picture has no camera to fly
        float length = flight == null ? Faces + Shared - Slide : DiveFrom + DiveTime;
        bool Show(float t)
        {
            for (int side = 0; side < 2; side++)
                for (int ghost = 0; ghost < Ghosts; ghost++)
                    cards[side][ghost].Position = FaceAt(side, t - ghost * .022f);
            _faces.Visible = t < Faces;
            float force = flight?.Invoke(Mathf.Clamp((t - DiveFrom) / DiveTime, 0, 1)) ?? 0;
            _rush.Visible = force > .005f;
            _blur.SetShaderParameter("force", force);
            return t < length;
        }
        float now = 0;
        for (; now < length - Shared; now += (float)GetProcessDeltaTime())
        {
            if (_skip || Pace.Skipping)
            {
                Leave();
                return false;
            }
            Show(now);
            await Pace.Frame(this);
        }
        _handedOver = true;
        GoOn();
        return true;

        async void GoOn()
        {
            while (!_left && Show(now))
            {
                await Pace.Frame(this);
                now += (float)GetProcessDeltaTime();
            }
        }
    }

    bool _left, _handedOver;

    /// <summary>The map is covered by the fight: everything as it was.</summary>
    public void Leave()
    {
        _left = true;
        Visible = _handedOver = false;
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
    Vector2 FaceAt(int side, float t)
    {
        float outside = Size.X + 40, home = FaceEdge;
        float x = t < Slide ? Mathf.Lerp(outside, home, Ease(Mathf.Clamp(t / Slide, 0, 1), 2.2f))
            : t < Slide + Hold ? home
            : Mathf.Lerp(home, outside, 1 - Ease(1 - Mathf.Clamp((t - Slide - Hold) / Slide, 0, 1), 2.2f));
        return new Vector2(side == 0 ? x : Size.X - FaceSize - x, FaceTop);
        static float Ease(float at, float power) => 1 - Mathf.Pow(1 - at, power);
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || _handedOver || !(Pace.IsConfirm(e) || Pace.IsCancel(e)))
            return;
        GetViewport().SetInputAsHandled();
        _skip = true;
    }
}
