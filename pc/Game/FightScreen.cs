using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Shows a fight step by step: the original's figures and movements before the remastered backgrounds.</summary>
public partial class FightScreen(GameTables tables, Figures figures, Texts texts) : Control
{
    public FightScreen() : this(null!, null!, null!) { }

    const int StageHeight = 136, GroundShift = FightPanel.GroundShift;
    /// <summary>
    /// Measured in the running original: a step for every picture of the screen, half a second of rest at the end; between
    /// the map and the fight the screen is black for 22 pictures, on the way back for 9.
    /// </summary>
    const double StepTime = Pace.Picture, FadeTime = 8 * Pace.Picture;
    const int After = 30, DarkBefore = 22, DarkAfter = 9;

    /// <summary>Which picture of its movement a soldier is at.</summary>
    sealed class Playing
    {
        public int Motion = -1, Frame, Left, LastStep;
        public Motion Started;
    }

    /// <summary>0x06042FA0: the fights shown on the title rest longer, before and after.</summary>
    const int DemoBefore = 21, DemoAfter = 120;

    readonly FightArt _art = new(tables);
    readonly Dictionary<Soldier, Playing> _playing = [];
    readonly FightPanel _panel = new(tables, texts);
    readonly Scenery _scenery = new() { ShowBehindParent = true };
    FightLights _lights = null!;
    readonly ColorRect _black = new() { Color = Colors.Black };
    Fight? _fight;
    Member[] _members = [];
    Texture2D? _left, _right;
    bool _skip, _demo;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        TextureFilter = TextureFilterEnum.Nearest;
        AddChild(_scenery);
        _lights = new FightLights(() => Dot) { DrawFires = DrawFires, DustAt = _scenery.DustAt };
        AddChild(_lights);
        AddChild(_scenery.Front);
        _scenery.Shines = () => _lights.Shines;
        _scenery.Shades = Shades;
        AddChild(_panel);
        _black.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _black.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_black);
        Visible = false;
    }

    /// <param name="story">Fights of the story begin without a battle cry.</param>
    /// <param name="caption">For the title: what the fight shows, in the place of faces and values.</param>
    public async Task Play(FightScene scene, Battle? battle, bool story = false, string? caption = null, Entrance? entrance = null)
    {
        _demo = caption != null;
        _panel.Visible = false;
        Visible = true;
        _sinceEntry = entrance == null ? Settled : 0;
        if (entrance == null)
            await Dark(true);
        else
            _black.Color = Colors.Transparent;
        _fight = scene.Fight;
        _members = [scene.Attacker, scene.Defender];
        _playing.Clear();
        _skip = false;
        if (Settings.Now.FightLights && Settings.Now.FightScenery)
            _lights.Begin(_fight);
        var stage = _fight.Stage;
        (_left, _right) = (Background(stage.LeftBackground), Background(stage.RightBackground));
        ShowScenery(_fight);
        if (caption != null)
            _panel.Tell(Size, caption);
        else
            _panel.Show(Size, battle!.Save.Scenario, PanelSide.Of(battle, _members[0], _fight.Attacker.Side.Hp), PanelSide.Of(battle, _members[1], _fight.Defender.Side.Hp));
        _panel.Visible = true;
        void Cry(Member m)
        {
            if (!story && !Settings.Now.FastFights && HasCry(m.Unit))
                Sounds.Cry();
        }
        if (!stage.Split)
            Cry(scene.Attacker);
        if (entrance != null)
        {
            _entrance = entrance;
            for (Settle(0); _sinceEntry < MarchFrom && !_skip && !Pace.Skipping; Settle(GetProcessDeltaTime()))
                await Pace.Frame(this);
        }
        else
        {
            await Pace.Pictures(this, DarkBefore);
            await Dark(false);
        }
        Cry(scene.Defender);
        if (_demo)
            await Pace.Pictures(this, DemoBefore);
        while (!_skip && _fight.MarchIn())
            await Step();
        while (!_skip && !_fight.Over)
        {
            _fight.Step();
            await Step();
        }
        if (_skip)
        {
            _fight.Play();
            Arrive();
        }
        while (!_skip && _fight.WalkHome())
            await Step();
        ShowHp();
        QueueRedraw();
        if (!story && !_demo)
        {
            int[] left = [_fight.Attacker.Side.Hp - _fight.Attacker.Lost, _fight.Defender.Side.Hp - _fight.Defender.Lost];
            for (int i = 0; i < 2; i++)
                if (left[1 - i] <= 0)
                    _panel.SetExp(i, Growth.ExpWith(_members[i].Unit, Aftermath.WorthOf(tables, _members[1 - i])));
            if (left.Min() <= 0)
                Sounds.Effect(Sounds.Decide);               // 0x06021338: somebody got experience for a defeated one
        }
        await Pace.Pictures(this, _demo ? DemoAfter : After);
        await Dark(true);
        Sounds.Silence();
        _panel.Visible = false;
        _lights.End();
        _fight = null;
        _scenery.Hide();
        QueueRedraw();
        await Pace.Pictures(this, DarkAfter);
        await Dark(false);
        Visible = false;
    }

    /// <summary>0x06043920, the epilogue: somebody alone in his place, with nothing in the panel. <see cref="StepOn"/> moves him.</summary>
    public void Stand(Fight fight, Member who)
    {
        _panel.Empty(Size);
        (_fight, _members, _demo, Visible) = (fight, [who, who], true, true);
        _playing.Clear();
        _black.Color = Colors.Transparent;
        (_left, _right) = (Background(fight.Stage.LeftBackground), Background(fight.Stage.RightBackground));
        ShowScenery(fight);
        Advance();
        QueueRedraw();
    }

    public Task StepOn()
    {
        _fight!.Step();
        return Step();
    }

    void ShowScenery(Fight fight)
    {
        _scenery.Hide();
        SelfModulate = Colors.White;
        if (!Settings.Now.FightScenery)
            return;
        _scenery.Show(fight.Stage, _left!, _right!, Size, fight);
        SelfModulate = _scenery.Figures;
        PlaceScenery();
    }

    /// <summary>It comes nearer together with the figures and opens like them.</summary>
    void PlaceScenery()
    {
        foreach (var part in new[] { _scenery, _scenery.Front })
            (part.Position, part.Scale) = (Origin, Vector2.One * Zoomed);
        (_lights.Position, _lights.Scale) = (Origin, Vector2.One * Zoomed);
        if (_scenery.Visible)
            _scenery.Open(_sinceEntry < Settled, Entrance.Point, Hole);
    }

    /// <summary>
    /// After an <see cref="Entrance"/> the fight opens in the point everything is drawn into, grows towards the viewer, and
    /// the panel comes up from below; meanwhile the soldiers march in.
    /// </summary>
    const double Settled = .5, PanelFrom = .1, PanelTime = .26, Open = Entrance.Shared, MarchFrom = .24;
    const float Farther = .55f, Widest = 1.9f;
    readonly ShaderMaterial _hole = new() { Shader = GD.Load<Shader>("res://look/opening.gdshader") };
    double _sinceEntry = Settled;
    Entrance? _entrance;

    void Settle(double time)
    {
        if (_sinceEntry >= Settled)
            return;
        _sinceEntry = Math.Min(Settled, _sinceEntry + time);
        float up = 1 - Mathf.Pow(1 - (float)Math.Clamp((_sinceEntry - PanelFrom) / PanelTime, 0, 1), 3);
        _panel.Position = PanelBox.Position + new Vector2(0, PanelBox.Size.Y * (1 - up));
        bool open = _sinceEntry >= Open;
        _panel.ZIndex = open ? 0 : 2;                       // it is not drawn in
        Material = open ? null : _hole;
        _hole.SetShaderParameter("hole_middle", Entrance.Point);
        _hole.SetShaderParameter("hole", Hole);
        PlaceScenery();
        QueueRedraw();
        if (!open)
            return;
        _entrance?.Leave();
        _entrance = null;
    }

    /// <summary>At once, whatever is still moving.</summary>
    void Arrive() => Settle(Settled);

    float Zoomed => 1 - Farther * Mathf.Pow(1 - (float)(_sinceEntry / Settled), 2);
    /// <summary>How far the fight has opened, in heights of the screen.</summary>
    float Hole => _sinceEntry >= Open ? Scenery.WholeHole : Widest * Mathf.Pow((float)(_sinceEntry / Open), 1.7f);
    /// <summary>Where the picture's upper left corner is; it grows from the point where the fight opens.</summary>
    Vector2 Origin => (Entrance.Point * Size).Lerp(new Vector2(0, -(_fight is { } f ? FightPanel.CutAbove(f.Stage) : FightPanel.CutOff) * Dot), Zoomed);

    static Texture2D Background(int n) => Assets.Texture($"terrain/{n:D2}.png");

    Task Dark(bool on) => Pace.Over(this, FadeTime, t => _black.Color = Colors.Black with { A = on ? t : 1 - t });

    void MakeNoise()
    {
        foreach (var noise in _fight!.Noises.Distinct())
            if (noise is { Sound: FightSound.Scream, By: { } fallen })
                Sounds.Scream(_members[fallen.Side], tables);
            else
                Sounds.Effect((int)noise.Sound);
    }

    /// <summary>0x06036EB8: townspeople and other quiet ones.</summary>
    static bool HasCry(Unit u) => u.Id is not (17 or 18 or >= 57 and <= 108 or >= 120 and <= 126 or >= 140 and <= 148
        or >= 151 and <= 155 or 166 or 212 or 217 or 218);

    double _owed;

    async Task Step()
    {
        Settle(StepTime);
        Advance();
        _lights.Follow();
        if (_scenery.Visible)
            _scenery.Follow();
        MakeNoise();
        ShowHp();
        QueueRedraw();
        _owed += Pace.Skipping ? StepTime / 8 : StepTime;
        while (_owed > 0)
        {
            await Pace.Frame(this);
            _owed -= Math.Min(GetProcessDeltaTime(), .1 * Engine.TimeScale);
        }
    }

    public override void _Input(InputEvent e)
    {
        if (_fight == null || !Visible || _demo || !(Pace.IsConfirm(e) || Pace.IsCancel(e)))
            return;
        GetViewport().SetInputAsHandled();
        _skip = true;
    }

    /// <summary>0x06035F70: every picture stays for its time; after the last one comes the motion that follows.</summary>
    void Advance()
    {
        foreach (var s in _fight!.Soldiers)
        {
            if (!s.OnStage)
                continue;
            if (!_playing.TryGetValue(s, out var p))
                _playing[s] = p = new Playing();
            int movements = MovementsOf(s);
            if (p.Motion < 0 || p.Started != s.Motion || s.Step < p.LastStep)
                (p.Motion, p.Started, p.Frame, p.Left) = ((int)s.Motion, s.Motion, 0, _art.FrameTime(movements, (int)s.Motion, 0));
            else if (--p.Left <= 0)
            {
                if (++p.Frame >= _art.FrameCount(movements, p.Motion))
                    (p.Motion, p.Frame) = (_art.Next(movements, p.Motion), 0);
                p.Left = _art.FrameTime(movements, p.Motion, p.Frame);
            }
            p.LastStep = s.Step;
        }
    }

    int MovementsOf(Soldier s) => _art.MovementsOf(_members[s.Side].Unit.Id, s.Class, _members[s.Side].IsCommander);

    // ------------------------------------------------------------ the picture

    public Rect2 PanelBox => FightPanel.PlaceOn(Size);

    float Dot => Size.X / Stage.Width;

    public override void _Draw()
    {
        if (_fight is not { } fight)                         // only the map growing dark or light again
            return;
        bool coming = _sinceEntry < Open, plain = !_scenery.Visible;
        if (!coming && plain)                                // until then the map is seen through it
            DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        if (plain && Zoomed < 1)
            DrawAround(fight.Stage, Origin);
        DrawSetTransform(Origin, 0, Vector2.One * Zoomed);
        if (plain)
            DrawStage(fight.Stage);
        var things = fight.Soldiers.Where(s => s.OnStage && _playing.ContainsKey(s)).Select(s => (s.Z, (Action)(() => DrawSoldier(this, s, _lights.On(s)))))
            .Concat(fight.Effects.Where(e => e.Drawn).Select(e => (e.Z, (Action)(() => DrawEffect(this, e)))))
            .Concat(plain ? [] : _scenery.Dust(this)).Concat(_lights.Among(this));
        foreach (var (_, draw) in things.OrderByDescending(t => t.Item1))
            draw();
        if (fight.Stage.Split)
            DrawRect(new Rect2(Stage.Middle * Dot - 4, 0, 8, StageHeight * Dot), Colors.Black);
        DrawSetTransform(Vector2.Zero);
    }

    /// <summary>Seen from farther away the picture is too small: it goes on mirrored on all sides.</summary>
    void DrawAround(Stage stage, Vector2 place)
    {
        var size = new Vector2(Stage.Width, StageHeight) * Dot;
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
                if (x != 0 || y != 0)
                {
                    var corner = new Vector2(x == 0 ? 0 : x < 0 ? 0 : 2 * size.X, y == 0 ? 0 : y < 0 ? 0 : 2 * size.Y);
                    DrawSetTransform(place + corner * Zoomed, 0, new Vector2(x == 0 ? 1 : -1, y == 0 ? 1 : -1) * Zoomed);
                    DrawStage(stage);
                }
    }

    void DrawStage(Stage stage)
    {
        const int half = Stage.Middle;
        if (stage.Split)
        {
            DrawPart(_left!, 0, half, 0, stage.LeftMirrored);
            DrawPart(_right!, half, half, half, stage.RightMirrored);
        }
        else
            DrawPart(_left!, 0, Stage.Width, 0, stage.LeftMirrored);
    }

    void DrawPart(Texture2D picture, int from, int width, int to, bool mirrored)
    {
        float k = picture.GetWidth() / (float)Stage.Width;
        var target = new Rect2(to * Dot, 0, (mirrored ? -width : width) * Dot, StageHeight * Dot);
        DrawTextureRectRegion(picture, target, new Rect2(from * k, 0, width * k, picture.GetHeight()));
    }

    /// <summary>What throws a shadow, and the place on the ground below it.</summary>
    IEnumerable<Shade> Shades() => (_fight?.Soldiers ?? []).Where(s => s.OnStage && _playing.ContainsKey(s))
        .Select(s => new Shade(new(s.ScreenX, _fight!.Stage.GroundAt(s.X) - s.Z), on => DrawSoldier(on, s, Colors.Black)));

    void DrawSoldier(CanvasItem on, Soldier s, Color? tint = null)
    {
        if (!_playing.TryGetValue(s, out var p))
            return;
        var look = figures.Of(_members[s.Side].Unit.Id, s.Class, _members[s.Side].IsCommander);
        foreach (var piece in _art.Pieces(MovementsOf(s), p.Motion, p.Frame))
            DrawPiece(piece, s.ScreenX, s.ScreenY, s.DrawnFacingLeft, look, tint, on);
    }

    void DrawPiece(FightPiece piece, int x, int y, bool left, (int Entry, Colours Colours) look, Color? tint = null, CanvasItem? on = null)
    {
        if (piece.Width == 0 || piece.Height == 0)
            return;
        const int perPicture = 64;                          // weapons lie in two entries one behind the other
        var t = piece.FromFigure ? figures.Piece(look.Entry, piece.Tile, piece.Width, piece.Height, look.Colours)
            : figures.Piece(figures.Weapons + piece.Tile / perPicture, piece.Tile % perPicture * 4, piece.Width, piece.Height,
                Colours.OfFight(piece.Palette));
        int px = left ? x - piece.X - piece.Width : x + piece.X;
        var box = new Rect2(px * Dot, (y + piece.Y + GroundShift) * Dot, piece.Width * Dot, piece.Height * Dot);
        if (piece.FlipX != left)
            box.Size = box.Size with { X = -box.Size.X };
        if (piece.FlipY)
            box.Size = box.Size with { Y = -box.Size.Y };
        (on ?? this).DrawTextureRect(t, box, false, tint);
    }

    /// <summary>Whatever burns or shines by itself, once more.</summary>
    void DrawFires(CanvasItem on)
    {
        foreach (var e in _fight?.Effects ?? [])
            if (e.Drawn && e.Kind is not (EffectKind.Arrow or EffectKind.Dust or EffectKind.SwarmDust or EffectKind.SwarmPiece or EffectKind.Swarm or EffectKind.Debris or EffectKind.Flash or EffectKind.MuzzleLight))
                DrawEffect(on, e);
    }

    void DrawEffect(CanvasItem on, Effect e)
    {
        int x = e.ScreenX, y = e.ScreenY;
        bool left = e.By?.Side == 1;
        var look = e.By is { } by ? figures.Of(_members[by.Side].Unit.Id, by.Class, _members[by.Side].IsCommander) : default;
        // turned over for the right side, but its place is not
        void DrawEffectPiece(FightPiece q) => DrawPiece(left ? q with { X = -q.X - q.Width } : q, x, y, left, look, on: on);
        switch (e)
        {
            case Projectile p:
                // the original counts these from the left edge of the weapon, whichever way it flies
                var piece = _art.Missile(p.Kind == EffectKind.Bolt, p.Weapon, p.Age);
                int edge = p.FliesLeft ? x - piece.Width : x;
                DrawPiece(piece with { X = p.FliesLeft ? -(edge + piece.X - x) - piece.Width : -piece.X }, x, y, p.FliesLeft, look, on: on);
                break;
            case HomingBolt:
                for (int i = 2; i >= 0; i--)
                    DrawEffectPiece(_art.Bolt(i));
                break;
            case Fragment:
                DrawEffectPiece(_art.Bolt(1));
                break;
            case SwarmPiece:
                DrawEffectPiece(_art.Bird(e.Sequence, e.Frame));
                break;
            case Lightning:
                DrawLightning(on, x, y, e.Age);
                break;
            case Laser:
                DrawRay(on, x, y - 20, left);
                break;
            case Flash:
                on.DrawRect(new Rect2(0, 0, Size.X, StageHeight * Dot), new Color(1, 1, 1, .5f));
                break;
            case SkyBlast or LaserGlow or MuzzleLight:
                Glow(on, x, y, e is SkyBlast ? 9 + e.Age % 4 : 5);
                break;
            case LightColumn:
                on.DrawRect(new Rect2((x - 14) * Dot, 0, 28 * Dot, (Stage.Bottom + GroundShift) * Dot), new Color(1, 1, .75f, .45f));
                on.DrawRect(new Rect2((x - 7) * Dot, 0, 14 * Dot, (Stage.Bottom + GroundShift) * Dot), new Color(1, 1, 1, .7f));
                break;
            default:
                if (e.Sequence >= 0)
                    DrawEffectPiece(_art.Film(e.Sequence, e.Frame));
                break;
        }
    }

    void Glow(CanvasItem on, int x, int y, float r)
    {
        var middle = new Vector2(x, y + GroundShift) * Dot;
        on.DrawCircle(middle, r * Dot, new Color(1, .6f, .1f, .45f));
        on.DrawCircle(middle, r * .7f * Dot, new Color(1, .9f, .4f, .8f));
        on.DrawCircle(middle, r * .4f * Dot, Colors.White);
    }

    void DrawLightning(CanvasItem on, int x, int y, int age)
    {
        var points = new List<Vector2>();
        for (int i = 0; i <= 8; i++)
            points.Add(new Vector2(x + (i == 8 ? 0 : ((x * 7 + i * 13 + age * 5) % 11) - 5) * 1.4f, (y + GroundShift) * i / 8f) * Dot);
        on.DrawPolyline([.. points], new Color(.3f, .6f, 1, .7f), 4 * Dot);
        on.DrawPolyline([.. points], Colors.White, 1.5f * Dot);
    }

    void DrawRay(CanvasItem on, int x, int y, bool left)
    {
        var box = new Rect2(left ? 0 : x * Dot, (y + GroundShift - 8) * Dot, (left ? x : Stage.Width - x) * Dot, 16 * Dot);
        on.DrawRect(box, new Color(.5f, .7f, 1, .6f));
        on.DrawRect(box.GrowIndividual(0, -4 * Dot, 0, -4 * Dot), Colors.White);
    }

    void ShowHp()
    {
        if (_demo)
            return;
        var sides = new[] { _fight!.Attacker, _fight.Defender };
        for (int i = 0; i < 2; i++)
            _panel.SetHp(i, sides[i].Side.Hp - sides[i].Lost);
    }
}
