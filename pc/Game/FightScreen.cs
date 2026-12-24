using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Shows a fight step by step: the original's figures and movements before the remastered backgrounds.</summary>
public partial class FightScreen(GameTables tables, Figures figures, Texts texts) : Control
{
    public FightScreen() : this(null!, null!, null!) { }

    const int StageHeight = 136, GroundShift = 10;
    /// <summary>Measured in the running original: a step for every picture of the screen, half a second of rest at the end.</summary>
    const double StepTime = 1 / 60.0, After = 30 / 60.0, FadeTime = 8 / 60.0, DarkTime = 15 / 60.0;

    /// <summary>Which picture of its movement a soldier is at.</summary>
    sealed class Playing
    {
        public int Motion = -1, Frame, Left, LastStep;
        public Motion Started;
    }

    /// <summary>0x06042FA0: the fights shown on the title rest longer, before and after.</summary>
    const double DemoBefore = 21 / 60.0, DemoAfter = 120 / 60.0;

    readonly FightArt _art = new(tables);
    readonly Dictionary<Soldier, Playing> _playing = [];
    readonly Control _panel = new();
    readonly Label[] _hp = new Label[2];
    readonly ColorRect _black = new() { Color = Colors.Black };
    Fight? _fight;
    Member[] _members = [];
    Texture2D? _left, _right;
    bool _skip, _demo;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        TextureFilter = TextureFilterEnum.Nearest;
        _panel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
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
        _sinceEntry = Settled;
        if (entrance == null)
            await Dark(true);
        _fight = scene.Fight;
        _members = [scene.Attacker, scene.Defender];
        _playing.Clear();
        _skip = false;
        var stage = _fight.Stage;
        (_left, _right) = (Background(stage.LeftBackground), Background(stage.RightBackground));
        if (caption != null)
            MakeCaption(caption);
        else
            MakePanel(battle!);
        _panel.Visible = true;
        void Cry(Member m)
        {
            if (!story && !Settings.Now.FastFights && HasCry(m.Unit))
                Sounds.Effect((int)FightSound.Cry);
        }
        if (!stage.Split)
            Cry(scene.Attacker);
        if (entrance != null)
        {
            entrance.Leave();
            _sinceEntry = 0;
            _black.Color = Colors.White;
        }
        else
        {
            await Pace.Seconds(this, DarkTime);
            await Dark(false);
        }
        Cry(scene.Defender);
        if (_demo)
            await Pace.Seconds(this, DemoBefore);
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
            Settle(Settled);
        }
        while (!_skip && _fight.WalkHome())
            await Step();
        ShowHp();
        QueueRedraw();
        if (!story && !_demo && (_fight.Attacker.Side.Hp <= _fight.Attacker.Lost || _fight.Defender.Side.Hp <= _fight.Defender.Lost))
            Sounds.Effect(Sounds.Decide);                   // 0x06021338: somebody got experience for a defeated one
        await Pace.Seconds(this, _demo ? DemoAfter : After);
        await Dark(true);
        Sounds.Silence();
        _panel.Visible = false;
        _fight = null;
        QueueRedraw();
        await Dark(false);
        Visible = false;
    }

    /// <summary>After an <see cref="Entrance"/> the white fades and the picture draws back to its place while the soldiers march in.</summary>
    const double Settled = .45;
    const float Closer = .5f;
    double _sinceEntry = Settled;

    void Settle(double time)
    {
        if (_sinceEntry >= Settled)
            return;
        _sinceEntry = Math.Min(Settled, _sinceEntry + time);
        _black.Color = Colors.White with { A = (float)Math.Max(0, 1 - _sinceEntry / .2) };
        if (_sinceEntry >= Settled)
            _black.Color = Colors.Black with { A = 0 };
    }

    float Zoomed => 1 + Closer * Mathf.Pow(1 - (float)(_sinceEntry / Settled), 3);

    static Texture2D Background(int n) => Assets.Texture($"terrain/{n:D2}.png");

    async Task Dark(bool on)
    {
        for (double t = 0; t < FadeTime && !Pace.Skipping; t += GetProcessDeltaTime())
        {
            _black.Color = Colors.Black with { A = (float)(on ? t / FadeTime : 1 - t / FadeTime) };
            await Pace.Frame(this);
        }
        _black.Color = Colors.Black with { A = on ? 1 : 0 };
    }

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

    float Dot => Math.Min(Size.X / Stage.Width, Size.Y * .7556f / StageHeight);

    public override void _Draw()
    {
        if (_fight is not { } fight)                         // only the map growing dark or light again
            return;
        DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        float beside = (Size.X - Stage.Width * Dot) / 2;
        var still = new Vector2(Stage.Middle, 100) * Dot;     // the ground in the middle stays where it is
        DrawSetTransform(new Vector2(beside, 0) + still * (1 - Zoomed), 0, Vector2.One * Zoomed);
        DrawStage(fight.Stage);
        var things = fight.Soldiers.Where(s => s.OnStage && _playing.ContainsKey(s)).Select(s => (s.Z, (Action)(() => DrawSoldier(s))))
            .Concat(fight.Effects.Where(e => e.Drawn).Select(e => (e.Z, (Action)(() => DrawEffect(e)))));
        foreach (var (_, draw) in things.OrderByDescending(t => t.Item1))
            draw();
        if (fight.Stage.Split)
            DrawRect(new Rect2(Stage.Middle * Dot - 4, 0, 8, StageHeight * Dot), Colors.Black);
        DrawSetTransform(Vector2.Zero);
        DrawRect(new Rect2(0, 0, beside, Size.Y), Colors.Black);
        DrawRect(new Rect2(Size.X - beside, 0, beside, Size.Y), Colors.Black);
        DrawRect(new Rect2(0, StageHeight * Dot, Size.X, Size.Y), new Color(.01f, .01f, .06f));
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

    void DrawSoldier(Soldier s)
    {
        var p = _playing[s];
        var look = figures.Of(_members[s.Side].Unit.Id, s.Class, _members[s.Side].IsCommander);
        foreach (var piece in _art.Pieces(MovementsOf(s), p.Motion, p.Frame))
            DrawPiece(piece, s.ScreenX, s.ScreenY, s.DrawnFacingLeft, look);
    }

    void DrawPiece(FightPiece piece, int x, int y, bool left, (int Entry, Colours Colours) look, Color? tint = null)
    {
        if (piece.Width == 0 || piece.Height == 0)
            return;
        const int perPicture = 64;                          // weapons lie in two entries one behind the other
        var t = piece.FromFigure ? figures.Piece(look.Entry, piece.Tile, piece.Width, piece.Height, look.Colours)
            : figures.Piece(Figures.Weapons + piece.Tile / perPicture, piece.Tile % perPicture * 4, piece.Width, piece.Height,
                Colours.OfFight(piece.Palette));
        int px = left ? x - piece.X - piece.Width : x + piece.X;
        var box = new Rect2(px * Dot, (y + piece.Y + GroundShift) * Dot, piece.Width * Dot, piece.Height * Dot);
        if (piece.FlipX != left)
            box.Size = box.Size with { X = -box.Size.X };
        if (piece.FlipY)
            box.Size = box.Size with { Y = -box.Size.Y };
        DrawTextureRect(t, box, false, tint);
    }

    void DrawEffect(Effect e)
    {
        int x = e.ScreenX, y = e.ScreenY;
        bool left = e.By?.Side == 1;
        var look = e.By is { } by ? figures.Of(_members[by.Side].Unit.Id, by.Class, _members[by.Side].IsCommander) : default;
        // turned over for the right side, but its place is not
        void DrawEffectPiece(FightPiece q) => DrawPiece(left ? q with { X = -q.X - q.Width } : q, x, y, left, look);
        switch (e)
        {
            case Projectile p:
                // the original counts these from the left edge of the weapon, whichever way it flies
                var piece = _art.Missile(p.Kind == EffectKind.Bolt, p.Weapon, p.Age);
                int edge = p.FliesLeft ? x - piece.Width : x;
                DrawPiece(piece with { X = p.FliesLeft ? -(edge + piece.X - x) - piece.Width : -piece.X }, x, y, p.FliesLeft, look);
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
                DrawLightning(x, y, e.Age);
                break;
            case Laser:
                DrawRay(x, y - 20, left);
                break;
            case Flash:
                DrawRect(new Rect2(0, 0, Size.X, StageHeight * Dot), new Color(1, 1, 1, .5f));
                break;
            case SkyBlast or LaserGlow or MuzzleLight:
                Glow(x, y, e is SkyBlast ? 9 + e.Age % 4 : 5);
                break;
            case LightColumn:
                DrawRect(new Rect2((x - 14) * Dot, 0, 28 * Dot, (Stage.Bottom + GroundShift) * Dot), new Color(1, 1, .75f, .45f));
                DrawRect(new Rect2((x - 7) * Dot, 0, 14 * Dot, (Stage.Bottom + GroundShift) * Dot), new Color(1, 1, 1, .7f));
                break;
            default:
                if (e.Sequence >= 0)
                    DrawEffectPiece(_art.Film(e.Sequence, e.Frame));
                break;
        }
    }

    void Glow(int x, int y, float r)
    {
        var middle = new Vector2(x, y + GroundShift) * Dot;
        DrawCircle(middle, r * Dot, new Color(1, .6f, .1f, .45f));
        DrawCircle(middle, r * .7f * Dot, new Color(1, .9f, .4f, .8f));
        DrawCircle(middle, r * .4f * Dot, Colors.White);
    }

    void DrawLightning(int x, int y, int age)
    {
        var points = new List<Vector2>();
        for (int i = 0; i <= 8; i++)
            points.Add(new Vector2(x + (i == 8 ? 0 : ((x * 7 + i * 13 + age * 5) % 11) - 5) * 1.4f, (y + GroundShift) * i / 8f) * Dot);
        DrawPolyline([.. points], new Color(.3f, .6f, 1, .7f), 4 * Dot);
        DrawPolyline([.. points], Colors.White, 1.5f * Dot);
    }

    void DrawRay(int x, int y, bool left)
    {
        var box = new Rect2(left ? 0 : x * Dot, (y + GroundShift - 8) * Dot, (left ? x : Stage.Width - x) * Dot, 16 * Dot);
        DrawRect(box, new Color(.5f, .7f, 1, .6f));
        DrawRect(box.GrowIndividual(0, -4 * Dot, 0, -4 * Dot), Colors.White);
    }

    // ------------------------------------------------------------ the panel below

    /// <summary>As in the original: a face at either end, the HP and VS in the middle, the values of both sides below.</summary>
    void MakePanel(Battle battle)
    {
        var box = EmptyPanel();
        float top = box.Position.Y;
        for (int side = 0; side < 2; side++)
        {
            var (m, other) = (_members[side], _members[1 - side]);
            float X(float x, float width) => side == 0 ? x : Size.X - x - width;
            Face(m.Unit, battle.Save.Scenario, new Rect2(X(FaceEdge, FaceSize), top + (box.Size.Y - FaceSize) / 2, FaceSize, FaceSize));
            var align = side == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            Text(texts.Class(m.Class), X(NameAt, 440), top + 28, 440, align);
            _hp[side] = Text("", X(NameAt, 440), top + 76, 440, align, null, 96);
            var v = Combat.Values(battle, m, new Cell(m.X, m.Y));
            int terrain = battle.Ground.TerrainAt(new Cell(m.X, m.Y));
            int cover = battle.Tables.TerrainDefence(battle.TroopType(m), terrain);
            Text($"{v.At,2}+{v.A,2}", X(ValuesAt, 140), top + 82, 140, align);
            Text($"{v.Df,2}+{v.D,2}", X(ValuesAt, 140), top + 118, 140, align);
            Text($"{cover,2}%", X(ValuesAt, 140), top + 154, 140, align);
        }
        const float width = 200;
        float middle = (Size.X - width) / 2;
        Text("VS", middle, top + 18, width, HorizontalAlignment.Center, null, 64);
        foreach (var (text, y) in new[] { ("AT", 82), ("DF", 118), ("지형", 154) })
            Text(text, middle, top + y, width, HorizontalAlignment.Center, Skin.Yellow);
        ShowHp();
    }

    PanelContainer EmptyPanel()
    {
        foreach (var child in _panel.GetChildren())
            child.QueueFree();
        float top = StageHeight * Dot;
        var box = Skin.Panel(WindowColour.Player);
        _panel.AddChild(box);
        box.Position = new Vector2(0, top);
        box.Size = new Vector2(Size.X, Size.Y - top);
        return box;
    }

    /// <summary>0x06042E50: four lines that begin 48 dots from the left.</summary>
    void MakeCaption(string caption)
    {
        const float left = 48, first = 30, line = 40;
        float top = EmptyPanel().Position.Y;
        foreach (var (text, i) in caption.Split('\n').Select((t, i) => (t, i)))
            Text(text, left * Dot, top + first + i * line, Size.X - 2 * left * Dot, HorizontalAlignment.Left);
    }

    const float FaceSize = 200, FaceEdge = 14, NameAt = 240, ValuesAt = 540;

    Label Text(string text, float x, float y, float width, HorizontalAlignment align, Color? colour = null, int size = Skin.TextSize)
    {
        var l = Skin.Label(text, colour, size);
        l.HorizontalAlignment = align;
        (l.Position, l.Size) = (new Vector2(x, y), new Vector2(width, size));
        _panel.AddChild(l);
        return l;
    }

    void Face(Unit u, int scenario, Rect2 place) =>
        Skin.AddPortrait(_panel, TalkWindow.PictureOf(scenario, u.Face << 8 | u.SmallFace), place);

    void ShowHp()
    {
        if (_demo)
            return;
        var sides = new[] { _fight!.Attacker, _fight.Defender };
        for (int i = 0; i < 2; i++)
            _hp[i].Text = (sides[i].Side.Hp - sides[i].Lost).ToString();
    }
}
