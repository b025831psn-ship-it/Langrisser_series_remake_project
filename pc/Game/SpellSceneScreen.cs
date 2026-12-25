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
    const double PicturesPerSecond = 60;
    /// <summary>As for fights, which are the same screen.</summary>
    const int DarkBefore = 22, DarkAfter = 9;

    sealed partial class Canvas : Node2D
    {
        public Action<Canvas> Draws = _ => { };
        public override void _Draw() => Draws(this);
    }

    readonly FightArt _art = new(tables);
    readonly TextureRect _back = new() { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore };
    readonly ShaderMaterial _tint = new() { Shader = GD.Load<Shader>("res://look/tint.gdshader") };
    readonly Control _stage = new() { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
    readonly FightPanel _panel = new(tables, texts);
    readonly Canvas _figures = new();
    readonly ColorRect _black = new() { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
    readonly Scenery _scenery = new();
    SpellLayer _spell = null!;
    SpellLights _lights = null!;

    Member? _caster, _other;
    (int X, int Y)? _otherAt;
    int _otherFrame, _otherLeft;
    ScenePicture? _now;
    (int Caster, int Other) _grounds;
    int _motion, _frame, _left;
    bool _skip;

    float Dot => Size.X / Stage.Width;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        TextureFilter = TextureFilterEnum.Nearest;
        _back.Material = _tint;
        _figures.Draws = DrawFigures;
        _spell = new SpellLayer(tables, p => (new Vector2(p.X + p.Width / 2f, p.Y + p.Height / 2f) * Dot, Dot));
        _lights = new SpellLights(_ => Vector2.Zero, () => Dot) { DrawPieces = _spell.DrawOn, Changed = Light };
        AddChild(_stage);
        foreach (var part in new Node[] { _back, _scenery, _figures, _spell, _lights, _scenery.Front })
            _stage.AddChild(part);
        _scenery.Shades = Shades;
        AddChild(_panel);
        AddChild(_black);
        _black.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Visible = false;
    }

    public async Task Play(Battle battle, int spell, Member caster, Member? target, (PanelSide Caster, PanelSide? Target) sides)
    {
        var scene = new SpellScene(battle, spell, caster, target, new Rng(SpellPictures.NextSeed));
        (_caster, _now, _motion, _frame, _skip) = (caster, null, (int)Motion.Stand, 0, false);
        _left = _art.FrameTime(Movements, _motion, 0);
        (_other, _otherAt, _otherFrame, _otherLeft) = (target, scene.Other, 0, 0);
        _stage.Visible = _panel.Visible = false;
        Visible = true;
        await Dark(true);
        _stage.Size = new Vector2(Size.X, (StageHeight - FightPanel.CutOff) * Dot);
        _back.Position = _figures.Position = _spell.Position = _lights.Position = _scenery.Position = _scenery.Front.Position = new Vector2(0, -FightPanel.CutAbove(scene.Stage) * Dot);
        _back.Texture = Assets.Texture($"terrain/{scene.Stage.LeftBackground:D2}.png");
        (_back.Size, _back.FlipH) = (new Vector2(Size.X, StageHeight * Dot), scene.Stage.LeftMirrored);
        _scenery.Hide();
        if (Settings.Now.FightScenery)
            _scenery.Show(scene.Stage, _back.Texture, _back.Texture, Size);
        _back.Visible = !_scenery.Visible;
        _figures.SelfModulate = _scenery.Figures;
        _grounds = (scene.Ground, scene.OtherGround);
        _tint.SetShaderParameter("tint", Vector3.Zero);
        _tint.SetShaderParameter("shift", 0);
        _panel.Show(Size, battle.Save.Scenario, sides.Caster, sides.Target, spell);
        _stage.Visible = _panel.Visible = true;
        await Pace.Pictures(this, DarkBefore);
        await Dark(false);

        bool lit = Settings.Now.SpellLights;
        if (lit)
            _lights.Begin(spell, onStage: true);

        double time = 0;
        int shown = 0;
        foreach (var picture in scene.Play())
        {
            if (_skip)
                break;
            Advance(picture.Motion);
            if (lit)
                _lights.Step(picture.Spell);
            foreach (int s in picture.Spell.Sounds.Where(s => s != SpellPictures.StopSound))
                Sounds.Effect(s);
            if (++shown <= time * PicturesPerSecond)        // a slow computer leaves out pictures, never sounds
                continue;
            _now = picture;
            var (r, g, b) = picture.Spell.Tint;
            _tint.SetShaderParameter("tint", new Vector3(r, g, b) / 255);
            _tint.SetShaderParameter("shift", picture.Spell.ShakeX / (float)Stage.Width * (_back.FlipH ? -1 : 1));
            _scenery.Tint(new Vector3(r, g, b) / 255 - Vector3.One * _lights.Gloom * .55f, picture.Spell.ShakeX);
            _spell.Show(spell, picture.Spell, onStage: true);
            _figures.QueueRedraw();
            while (time * PicturesPerSecond < shown)
            {
                await Pace.Frame(this);
                time += GetProcessDeltaTime() * (Pace.Skipping ? 8 : 1);
            }
        }
        _spell.Clear();
        _lights.End();
        await Dark(true);
        _lights.Clear();
        Light();
        _stage.Visible = _panel.Visible = false;
        _scenery.Hide();
        _now = null;
        await Pace.Pictures(this, DarkAfter);
        await Dark(false);
        Visible = false;
    }

    /// <summary>The ground and the figures shine back what the spell throws on them.</summary>
    void Light()
    {
        const float figure = .16f, reach = 34;
        var lights = _lights.Shines;
        _scenery.Shine(lights.Select(l => (l.Cell + new Vector2(0, GroundShift), l.Reach * reach / 2, Mathf.Min(l.Strength * .30f, 1.1f), l.Colour)));
        var sum = Colors.White * (1 - .35f * _lights.Gloom);
        foreach (var l in lights.Take(4))
            sum += l.Colour * l.Strength * figure;
        _figures.Modulate = sum with { A = 1 };
    }

    public override void _Input(InputEvent e)
    {
        if (_now == null || !Visible || !(Pace.IsConfirm(e) || e is InputEventKey { Pressed: true, Keycode: Key.Escape or Key.X }))
            return;
        GetViewport().SetInputAsHandled();
        _skip = true;
    }

    Task Dark(bool on) => Pace.Over(this, 8 * Pace.Picture, t => _black.Color = Colors.Black with { A = on ? t : 1 - t });

    // ------------------------------------------------------------ the caster

    int Movements => _art.MovementsOf(_caster!.Unit.Id, _caster.Class, _caster.IsCommander);

    int MovementsOf(Member m) => _art.MovementsOf(m.Unit.Id, m.Class, m.IsCommander);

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
        if (_otherAt == null || --_otherLeft > 0)
            return;
        int movements = MovementsOf(_other!);
        if (_otherLeft == 0)
            _otherFrame = (_otherFrame + 1) % _art.FrameCount(movements, (int)Motion.Stand);
        _otherLeft = _art.FrameTime(movements, (int)Motion.Stand, _otherFrame);
    }

    IEnumerable<Shade> Shades()
    {
        if (_now is not { } now)
            yield break;
        if (_otherAt is { } o)
            yield return new(new(o.X, _grounds.Other), on => DrawOther(on, Colors.Black));
        yield return new(new(now.X, _grounds.Caster), on => DrawCaster(on, now, Colors.Black));
    }

    void DrawOther(CanvasItem on, Color? colour = null)
    {
        if (_otherAt is { } o)
            foreach (var piece in _art.Pieces(MovementsOf(_other!), (int)Motion.Stand, _otherFrame))
                DrawPiece(on, piece, o.X, o.Y, figures.Of(_other!), left: true, colour);
    }

    void DrawCaster(CanvasItem on, ScenePicture now, Color? colour = null)
    {
        foreach (var piece in _art.Pieces(Movements, _motion, _frame))
            DrawPiece(on, piece, now.X, now.Y, figures.Of(_caster!), colour: colour);
    }

    void DrawFigures(Canvas canvas)
    {
        if (_now is not { } now || _caster is not { } caster)
            return;
        DrawOther(canvas);
        DrawCaster(canvas, now);
        var look = figures.Of(caster);
        foreach (var b in now.Bolts.Reverse())
            DrawPiece(canvas, _art.Bolt(b.Part), b.X, b.Y, look);
    }

    void DrawPiece(CanvasItem canvas, FightPiece piece, int x, int y, (int Entry, Colours Colours) look, bool left = false, Color? colour = null)
    {
        if (piece.Width == 0 || piece.Height == 0)
            return;
        const int perPicture = 64;                          // weapons lie in two entries one behind the other
        var t = piece.FromFigure ? figures.Piece(look.Entry, piece.Tile, piece.Width, piece.Height, look.Colours)
            : figures.Piece(Figures.Weapons + piece.Tile / perPicture, piece.Tile % perPicture * 4, piece.Width, piece.Height, Colours.OfFight(piece.Palette));
        var box = new Rect2((left ? x - piece.X - piece.Width : x + piece.X) * Dot, (y + piece.Y + GroundShift) * Dot, piece.Width * Dot, piece.Height * Dot);
        if (piece.FlipX != left)
            box.Size = box.Size with { X = -box.Size.X };
        if (piece.FlipY)
            box.Size = box.Size with { Y = -box.Size.Y };
        canvas.DrawTextureRect(t, box, false, colour);
    }
}
