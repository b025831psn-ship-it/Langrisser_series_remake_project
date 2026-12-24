using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Not in the original: after the third game (Saturn), whose faces slide in before the camera dives onto the battlefield. Its times, taken from a film of it: faces about 1.3 s, view from above 1 s, dive 1 s, own troops 1 s; here all
/// of it is shorter, because the second game has many more fights. There the map becomes the fight's ground; here the flight
/// goes over into the fight's picture, and the faces into their places on the fight's panel.
/// </summary>
public partial class Entrance(MapScene scene, Func<IMapView> view) : Control
{
    public Entrance() : this(null!, null!) { }

    readonly ColorRect _rush = new() { MouseFilter = MouseFilterEnum.Ignore };
    /// <summary>They end on the fight's panel, so they lie in front of it.</summary>
    readonly Control _faces = new() { MouseFilter = MouseFilterEnum.Ignore, ZIndex = 1 };
    /// <summary>For comparison: the panel's framed faces from the start, already in their places.</summary>
    public static bool Framed { get; set; }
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
    const float DiveFrom = .35f, DiveTime = 1.95f, WithoutDive = 1.4f;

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
        foreach (var (who, side) in new[] { (attacker, 0), (defender, 1) })
            _faces.AddChild(new EntranceFace(TalkWindow.PictureOf(scene.Battle.Save.Scenario, who.Unit.Face << 8 | who.Unit.SmallFace), side == 1, Framed) { Size = Size });
        var flight = (view() as StageView)?.Dive(Place(attacker), Place(defender));     // the Saturn's flat picture has no camera to fly
        float length = flight == null ? WithoutDive : DiveFrom + DiveTime;
        bool Show(float t)
        {
            foreach (var face in _faces.GetChildren().OfType<EntranceFace>())
                face.Show(t, t - (length - Shared));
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
        foreach (var face in _faces.GetChildren())
            face.QueueFree();
        if (view() is StageView stage)
            stage.Focus(stage.Center, beyond: true);
    }

    static Vector2 Place(Member m) => new(m.X, m.Y);

    public override void _Input(InputEvent e)
    {
        if (!Visible || _handedOver || !(Pace.IsConfirm(e) || Pace.IsCancel(e)))
            return;
        GetViewport().SetInputAsHandled();
        _skip = true;
    }
}
