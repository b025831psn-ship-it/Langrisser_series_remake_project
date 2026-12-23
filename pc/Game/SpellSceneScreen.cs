using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// The scene before a spell: the caster comes in alone and calls it, drawn on the stage of the fights.
/// <see cref="SpellScene"/> says what happens; measures and times of growing dark are those of <see cref="FightScreen"/>.
/// </summary>
public partial class SpellSceneScreen(GameTables tables, Figures figures, Texts texts) : Control
{
    public SpellSceneScreen() : this(null!, null!, null!) { }

    const int StageHeight = 136, GroundShift = 10;
    const double PicturesPerSecond = 60, FadeTime = 8 / PicturesPerSecond, DarkTime = 15 / PicturesPerSecond;

    sealed partial class Canvas : Node2D
    {
        public Action<Canvas> Draws = _ => { };
        public override void _Draw() => Draws(this);
    }

    readonly FightArt _art = new(tables);
    readonly TextureRect _back = new() { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore };
    readonly ShaderMaterial _tint = new() { Shader = GD.Load<Shader>("res://look/tint.gdshader") };
    readonly Control _stage = new() { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore }, _panel = new();
    readonly Canvas _figures = new();
    readonly ColorRect _black = new() { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
    SpellLayer _spell = null!;

    Member? _caster;
    ScenePicture? _now;
    int _motion, _frame, _left;
    bool _skip;

    float Dot => Size.X / Stage.Width;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        TextureFilter = TextureFilterEnum.Nearest;
        _back.Material = _tint;
        _figures.Draws = DrawFigures;
        _spell = new SpellLayer(p => (new Vector2(p.X + p.Width / 2f, p.Y + p.Height / 2f) * Dot, Dot));
        AddChild(_stage);
        foreach (var part in new Node[] { _back, _figures, _spell })
            _stage.AddChild(part);
        foreach (var part in new Control[] { _panel, _black })
        {
            AddChild(part);
            part.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        Visible = false;
    }

    public async Task Play(Battle battle, int spell, Member caster)
    {
        var scene = new SpellScene(battle, spell, caster, new Rng(Random.Shared.Next(1 << 16)));
        (_caster, _now, _motion, _frame, _skip) = (caster, null, (int)Motion.Stand, 0, false);
        _left = _art.FrameTime(Movements, _motion, 0);
        _stage.Visible = _panel.Visible = false;
        Visible = true;
        await Dark(true);
        _stage.Size = new Vector2(Size.X, StageHeight * Dot);
        _back.Texture = Assets.Texture($"terrain/{scene.Stage.LeftBackground:D2}.png");
        (_back.Size, _back.FlipH) = (_stage.Size, scene.Stage.LeftMirrored);
        _tint.SetShaderParameter("tint", Vector3.Zero);
        MakePanel(battle, spell);
        _stage.Visible = _panel.Visible = true;
        await Pace.Seconds(this, DarkTime);
        await Dark(false);

        double time = 0;
        int shown = 0;
        foreach (var picture in scene.Play())
        {
            if (_skip)
                break;
            Advance(picture.Motion);
            foreach (int s in picture.Spell.Sounds)
                Sounds.Effect(s);
            if (++shown <= time * PicturesPerSecond)        // a slow computer leaves out pictures, never sounds
                continue;
            _now = picture;
            var (r, g, b) = picture.Spell.Tint;
            _tint.SetShaderParameter("tint", new Vector3(r, g, b) / 255);
            _spell.Show(spell, picture.Spell, onStage: true);
            _figures.QueueRedraw();
            while (time * PicturesPerSecond < shown)
            {
                await Pace.Frame(this);
                time += GetProcessDeltaTime() * (Pace.Skipping ? 8 : 1);
            }
        }
        _spell.Clear();
        await Dark(true);
        _stage.Visible = _panel.Visible = false;
        _now = null;
        await Dark(false);
        Visible = false;
    }

    public override void _Input(InputEvent e)
    {
        if (_now == null || !Visible || !(Pace.IsConfirm(e) || e is InputEventKey { Pressed: true, Keycode: Key.Escape or Key.X }))
            return;
        GetViewport().SetInputAsHandled();
        _skip = true;
    }

    async Task Dark(bool on)
    {
        for (double t = 0; t < FadeTime && !Pace.Skipping; t += GetProcessDeltaTime())
        {
            _black.Color = Colors.Black with { A = (float)(on ? t / FadeTime : 1 - t / FadeTime) };
            await Pace.Frame(this);
        }
        _black.Color = Colors.Black with { A = on ? 1 : 0 };
    }

    // ------------------------------------------------------------ the caster

    int Movements => _art.MovementsOf(_caster!.Unit.Id, _caster.Class, _caster.IsCommander);

    /// <summary>0x06035F70: every picture stays for its time; after the last one comes the motion that follows.</summary>
    void Advance(Motion? begins)
    {
        if (begins is { } m)
            (_motion, _frame, _left) = ((int)m, 0, _art.FrameTime(Movements, (int)m, 0));
        else if (--_left <= 0)
        {
            if (++_frame >= _art.FrameCount(Movements, _motion))
                (_motion, _frame) = (_art.Next(Movements, _motion), 0);
            _left = _art.FrameTime(Movements, _motion, _frame);
        }
    }

    void DrawFigures(Canvas canvas)
    {
        if (_now is not { } now || _caster is not { } caster)
            return;
        var look = figures.Of(caster);
        foreach (var piece in _art.Pieces(Movements, _motion, _frame))
            DrawPiece(canvas, piece, now.X, now.Y, look);
        foreach (var b in now.Bolts.Reverse())
            DrawPiece(canvas, _art.Bolt(b.Part), b.X, b.Y, look);
    }

    void DrawPiece(Canvas canvas, FightPiece piece, int x, int y, (int Entry, Colours Colours) look)
    {
        if (piece.Width == 0 || piece.Height == 0)
            return;
        const int perPicture = 64;                          // weapons lie in two entries one behind the other
        var t = piece.FromFigure ? figures.Piece(look.Entry, piece.Tile, piece.Width, piece.Height, look.Colours)
            : figures.Piece(Figures.Weapons + piece.Tile / perPicture, piece.Tile % perPicture * 4, piece.Width, piece.Height, Colours.OfFight(piece.Palette));
        var box = new Rect2((x + piece.X) * Dot, (y + piece.Y + GroundShift) * Dot, piece.Width * Dot, piece.Height * Dot);
        if (piece.FlipX)
            box.Size = box.Size with { X = -box.Size.X };
        if (piece.FlipY)
            box.Size = box.Size with { Y = -box.Size.Y };
        canvas.DrawTextureRect(t, box, false);
    }

    // ------------------------------------------------------------ the panel below

    const float FaceSize = 200, FaceEdge = 14, NameAt = 240, ValuesAt = 540, LabelWidth = 200;

    /// <summary>The left half as in a fight; where the enemy would be stands the name of the spell.</summary>
    void MakePanel(Battle battle, int spell)
    {
        foreach (var child in _panel.GetChildren())
            child.QueueFree();
        float top = StageHeight * Dot, middle = (Size.X - LabelWidth) / 2;
        _panel.AddChild(new ColorRect { Color = new Color(.01f, .01f, .06f), Position = new Vector2(0, top), Size = new Vector2(Size.X, Size.Y - top) });
        var box = Skin.Panel(WindowColour.Player);
        _panel.AddChild(box);
        (box.Position, box.Size) = (new Vector2(0, top), new Vector2(Size.X, Size.Y - top));
        var m = _caster!;
        Face(m.Unit, battle.Save.Scenario, new Rect2(FaceEdge, top + (box.Size.Y - FaceSize) / 2, FaceSize, FaceSize));
        Text(texts.Class(m.Class), NameAt, top + 28, 440);
        Text(m.Hp.ToString(), NameAt, top + 76, 300, size: 96);
        var v = Combat.Values(battle, m, new Cell(m.X, m.Y));
        int cover = battle.Tables.TerrainDefence(battle.TroopType(m), battle.TerrainOf(m));
        foreach (var (label, value, y) in new[] { ("AT", $"{v.At,2}+{v.A,2}", 82), ("DF", $"{v.Df,2}+{v.D,2}", 118), ("지형", $"{cover,2}%", 154) })
        {
            Text(value, ValuesAt, top + y, 140);
            Text(label, middle, top + y, LabelWidth, Skin.Yellow).HorizontalAlignment = HorizontalAlignment.Center;
        }
        Text($"마법  {texts.Spell(spell)}", middle + LabelWidth, top + 82, Size.X - middle - LabelWidth, size: 64);
    }

    Label Text(string text, float x, float y, float width, Color? colour = null, int size = Skin.TextSize)
    {
        var l = Skin.Label(text, colour, size);
        (l.Position, l.Size) = (new Vector2(x, y), new Vector2(width, size));
        _panel.AddChild(l);
        return l;
    }

    /// <summary>The middle of the portrait in a silver frame.</summary>
    void Face(Unit u, int scenario, Rect2 place)
    {
        const int part = 176, rim = 12, above = 40;
        if (TalkWindow.PictureOf(scenario, u.Face << 8 | u.SmallFace) is not { } name)
            return;
        var picture = Assets.Texture($"portraits/{name}.png");
        _panel.AddChild(new TextureRect
        {
            Texture = new AtlasTexture { Atlas = picture, Region = new Rect2((picture.GetWidth() - part) / 2, above, part, part) },
            Position = place.Position + new Vector2(rim, rim), Size = new Vector2(part, part), MouseFilter = MouseFilterEnum.Ignore,
        });
        var frame = new Panel { Position = place.Position, Size = place.Size, MouseFilter = MouseFilterEnum.Ignore };
        var line = (StyleBoxTexture)Skin.Window(WindowColour.Dark).Duplicate();
        line.DrawCenter = false;
        frame.AddThemeStyleboxOverride("panel", line);
        _panel.AddChild(frame);
    }
}
