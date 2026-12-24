using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Not in the original, after the third game's way into fights and 태우's wishes: both faces come in, look at each
/// other for a moment, draw back and strike each other; everything is quickly drawn into the point where they met while the map sinks into the dark, and in it the fight opens.
/// </summary>
public partial class Entrance(MapScene scene, Func<IMapView> view) : Control
{
    public Entrance() : this(null!, null!) { }

    readonly ColorRect _rush = new() { MouseFilter = MouseFilterEnum.Ignore };
    /// <summary>Hides the map more and more.</summary>
    readonly ColorRect _shade = new() { MouseFilter = MouseFilterEnum.Ignore };
    readonly Control _faces = new() { MouseFilter = MouseFilterEnum.Ignore }, _sparks = new() { MouseFilter = MouseFilterEnum.Ignore };
    ShaderMaterial _blur = null!;
    bool _skip;

    public override void _Ready()
    {
        _blur = new ShaderMaterial { Shader = GD.Load<Shader>("res://look/rush.gdshader") };
        _rush.Material = _blur;
        _rush.ZIndex = 1;                                   // it takes the fight with it as well
        _blur.SetShaderParameter("middle", Point);
        _sparks.Draw += DrawSparks;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        foreach (var part in new Control[] { _shade, _faces, _sparks, _rush })
        {
            part.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(part);
        }
        Visible = false;
    }

    /// <summary>Where all of it goes, in parts of the screen: the middle of the fight's ground.</summary>
    public static readonly Vector2 Point = new(.5f, .44f);
    /// <summary>Both have come in and face each other; they draw back; they run at each other.</summary>
    public const float Arrived = .24f, BackFrom = .6f, ChargeFrom = .76f;
    /// <summary>The portraits meet; everything stands still for a moment; it begins to be drawn in.</summary>
    public const float Impact = .88f, Stop = .06f, SuckFrom = Impact + .18f;
    /// <summary>The last seconds of the flight are seen together with the fight.</summary>
    public const float Shared = .38f;
    const float DiveFrom = Impact - .04f, DiveTime = .84f, Length = DiveFrom + DiveTime;
    float _now;

    /// <summary>
    /// Comes back when the fight has to appear; the flight goes on beneath it until <see cref="Leave"/>. False: a button
    /// has ended it.
    /// </summary>
    public async Task<bool> Play(Member attacker, Member defender)
    {
        _skip = _left = false;
        scene.Casting = true;                               // neither HP nor cursor nor command range
        Visible = true;
        // the attacker comes from the left, where he stands in the fight as well
        foreach (var (who, side) in new[] { (attacker, 0), (defender, 1) })
            _faces.AddChild(new EntranceFace(TalkWindow.PictureOf(scene.Battle.Save.Scenario, who.Unit.Face << 8 | who.Unit.SmallFace), side == 1));
        var flight = (view() as StageView)?.Dive(Place(attacker), Place(defender));     // the Saturn's flat picture has no camera to fly
        bool met = false;
        bool Show(float t)
        {
            _now = t;
            if (!met && t >= Impact)
            {
                met = true;
                Sounds.Effect((int)FightSound.Clash);
            }
            foreach (var face in _faces.GetChildren().OfType<EntranceFace>())
                face.Show(t, Point * Size, Size.X);
            _shade.Color = new Color(.01f, .01f, .04f, Mathf.Clamp(t / Arrived, 0, 1) * .35f + .37f * Mathf.SmoothStep(SuckFrom, SuckFrom + .2f, t));
            _sparks.QueueRedraw();
            flight?.Invoke(Mathf.Clamp((t - DiveFrom) / DiveTime, 0, 1));
            float after = t - Impact, trembling = after < 0 ? 0 : .011f * Mathf.Exp(-after * 9);
            _rush.Visible = after >= 0;
            _blur.SetShaderParameter("shake", new Vector2(Mathf.Sin(after * 150), Mathf.Cos(after * 117)) * trembling);
            _blur.SetShaderParameter("ring", after * 2.4f);
            _blur.SetShaderParameter("blow", after < 0 ? 0 : .05f * Mathf.Exp(-after * 5));
            _blur.SetShaderParameter("force", .6f * Hill(t, SuckFrom - .05f, Length));
            _blur.SetShaderParameter("turn", 1.3f * Hill(t, SuckFrom - .05f, Length - .1f));
            _blur.SetShaderParameter("pull", 1.0f * Hill(t, SuckFrom - .05f, Length - .2f));
            return t < Length;
        }
        float now = 0;
        for (; now < Length - Shared; now += (float)GetProcessDeltaTime())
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

    static float Hill(float t, float from, float to) => t <= from || t >= to ? 0 : Mathf.Pow(Mathf.Sin((t - from) / (to - from) * Mathf.Pi), 2);

    /// <summary>Thick dots fly off where the portraits strike each other.</summary>
    void DrawSparks()
    {
        const int number = 46, dot = 5;
        const float time = .42f;
        float after = (_now - Impact) / time;
        if (after is < 0 or >= 1)
            return;
        var random = new Random(7);
        for (int i = 0; i < number; i++)
        {
            float angle = random.NextSingle() * Mathf.Tau, speed = .3f + random.NextSingle(), height = random.NextSingle() - .5f;
            var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * .8f) * speed * Size.Y * .75f;
            var from = Point * Size + new Vector2(0, height * Size.Y * .5f);
            for (int tail = 0; tail < 4; tail++)
            {
                float at = after - tail * .025f;
                if (at < 0)
                    break;
                var p = from + way * (1 - Mathf.Pow(1 - at, 2.5f)) + new Vector2(0, 160 * at * at);
                float size = dot * MathF.Ceiling((1 - after) * (tail == 0 ? 4 : 3 - tail * .5f));
                _sparks.DrawRect(new Rect2((p / dot).Round() * dot - Vector2.One * size / 2, Vector2.One * size),
                    tail == 0 ? new Color(1, 1, .8f) : new Color(1, .8f - .18f * tail, .15f));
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
