using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Shows a fight step by step: the original's figures and movements before the remastered backgrounds.</summary>
public partial class FightScreen(GameTables tables, Figures figures, Texts texts) : Control
{
    public FightScreen() : this(null!, null!, null!) { }

    const int StageHeight = 136, GroundShift = 10;
    const double StepTime = 1 / 30.0, After = .7;

    /// <summary>Which picture of its movement a soldier is at.</summary>
    sealed class Playing
    {
        public int Motion = -1, Frame, Left, LastStep;
        public Motion Started;
    }

    readonly FightArt _art = new(tables);
    readonly Dictionary<Soldier, Playing> _playing = [];
    readonly Control _panel = new();
    readonly Label[] _hp = new Label[2];
    readonly ColorRect _black = new() { Color = Colors.Black };
    Fight? _fight;
    Member[] _members = [];
    Texture2D? _left, _right;
    bool _skip;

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

    public async Task Play(FightScene scene, Battle battle)
    {
        _fight = scene.Fight;
        _members = [scene.Attacker, scene.Defender];
        _playing.Clear();
        _heard.Clear();
        _lost = 0;
        _skip = false;
        var stage = _fight.Stage;
        (_left, _right) = (Background(stage.LeftBackground), Background(stage.RightBackground));
        MakePanel(battle);
        Visible = true;
        await Dark(false);
        Sounds.Effect(Sounds.Shout);
        while (!_skip && _fight.MarchIn())
            await Step();
        while (!_skip && !_fight.Over)
        {
            _fight.Step();
            await Step();
        }
        if (_skip)
            _fight.Play();
        foreach (var p in _playing.Values)
            p.Left = 0;
        ShowHp();
        QueueRedraw();
        await Pace.Seconds(this, After);
        await Dark(true);
        Visible = false;
        _fight = null;
    }

    static Texture2D Background(int n) => Assets.Texture($"terrain/{n:D2}.png");

    async Task Dark(bool on)
    {
        for (int i = 1; i <= 6 && !Pace.Skipping; i++)
        {
            _black.Color = Colors.Black with { A = on ? i / 6f : 1 - i / 6f };
            await Pace.Seconds(this, .025);
        }
        _black.Color = Colors.Black with { A = on ? 1 : 0 };
    }

    readonly HashSet<Effect> _heard = [];
    int _lost;

    /// <summary>One noise for each new thing in the air and for blows that hit; the original's exact moments were not taken over.</summary>
    void MakeNoise()
    {
        int lost = _fight!.Attacker.Lost + _fight.Defender.Lost;
        if (lost > _lost)
            Sounds.Effect(Sounds.Blade);
        _lost = lost;
        foreach (var e in _fight.Effects)
            if (_heard.Add(e) && NoiseOf(e) is { } number)
                Sounds.Effect(number);
    }

    static int? NoiseOf(Effect e) => e switch
    {
        Projectile => Sounds.Arrow, Fireball or HomingBolt => 8, SkyBlast => 20, Lightning or LightColumn => 23, Laser => 24, Swarm => 25,
        Film => 18, _ => null,
    };

    double _owed;

    async Task Step()
    {
        Advance();
        MakeNoise();
        ShowHp();
        QueueRedraw();
        _owed += Pace.Skipping ? StepTime / 8 : StepTime;
        while (_owed > 0)
        {
            await Pace.Frame(this);
            _owed -= Math.Min(GetProcessDeltaTime(), .1);
        }
    }

    public override void _Input(InputEvent e)
    {
        if (_fight == null || !Visible || !(Pace.IsConfirm(e) || e is InputEventKey { Pressed: true, Keycode: Key.Escape or Key.X }))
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

    float Dot => Size.X / Stage.Width;

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        if (_fight is not { } fight)
            return;
        DrawStage(fight.Stage);
        var things = fight.Soldiers.Where(s => s.OnStage && _playing.ContainsKey(s)).Select(s => (s.Z, (Action)(() => DrawSoldier(s))))
            .Concat(fight.Effects.Where(e => e.Drawn).Select(e => (e.Z, (Action)(() => DrawEffect(e)))));
        foreach (var (_, draw) in things.OrderByDescending(t => t.Item1))
            draw();
        if (fight.Stage.Split)
            DrawRect(new Rect2(Stage.Middle * Dot - 4, 0, 8, StageHeight * Dot), Colors.Black);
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

    void MakePanel(Battle battle)
    {
        foreach (var child in _panel.GetChildren())
            child.QueueFree();
        float top = StageHeight * Size.X / Stage.Width;
        var (from, to) = (new Cell(_members[0].X, _members[0].Y), new Cell(_members[1].X, _members[1].Y));
        for (int side = 0; side < 2; side++)
        {
            var (m, stands) = (_members[side], side == 0 ? from : to);
            var box = Skin.Panel(MapScene.SideOf(m.Unit));
            _panel.AddChild(box);
            box.Position = new Vector2(side == 0 ? 12 : Size.X / 2 + 6, top + 10);
            box.Size = new Vector2(Size.X / 2 - 18, Size.Y - top - 20);
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 24);
            box.AddChild(row);
            row.AddChild(Skin.Picture(figures.Icon(m), new Vector2(120, 120)));
            var lines = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddChild(lines);
            lines.AddChild(Skin.Label(m.IsCommander ? texts.Name(m.Unit.Id) : texts.Class(m.Class), Skin.Yellow));
            lines.AddChild(Skin.Label(m.IsCommander ? $"{texts.Class(m.Class)}  레벨 {m.Unit.Level}" : $"{texts.Name(m.Unit.Id)} 부대"));
            var v = Combat.Values(battle, m, stands);
            int cover = battle.Tables.TerrainDefence(battle.TroopType(m), battle.Ground.TerrainAt(stands));
            lines.AddChild(Skin.Label($"AT {v.At}{Bonus(v.A)}  DF {v.Df}{Bonus(v.D)}  지형 {cover}%", Skin.Green));
            _hp[side] = Skin.Label("", null, 96);
            _hp[side].SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(_hp[side]);
        }
        ShowHp();
    }

    static string Bonus(int v) => v == 0 ? "" : $"+{v}";

    void ShowHp()
    {
        var sides = new[] { _fight!.Attacker, _fight.Defender };
        for (int i = 0; i < 2; i++)
            _hp[i].Text = (sides[i].Side.Hp - sides[i].Lost).ToString();
    }
}
