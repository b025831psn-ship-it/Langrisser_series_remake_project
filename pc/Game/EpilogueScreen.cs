using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What follows the last scene of the story: 0x06043BC8, the staff (0x06013678) and the end (0x06013350).</summary>
public static class LastPages
{
    /// <summary>Returns when somebody presses a button at the very last picture; the original stays there for ever.</summary>
    /// <param name="ending">The "next scenario" of the last one, 80 to 94.</param>
    /// <param name="skipped">For checks: so many of the three parts are left out.</param>
    public static async Task Show(Control over, GameTables tables, SaveData save, int ending, int skipped = 0)
    {
        if (skipped < 1)
        {
            var told = new EpilogueScreen(tables, save, ending);
            over.AddChild(told);
            await told.Run();
            told.QueueFree();
        }
        if (skipped < 2)
        {
            var staff = new StaffRoll();
            over.AddChild(staff);
            await staff.Run();
            staff.QueueFree();
        }
        var end = new TheEnd(ending);
        over.AddChild(end);
        await end.Run();
        end.QueueFree();
    }
}

/// <summary>0x06036F28: the frame along the bottom of fights and of the epilogue. Where there is less room than in the original its columns are shorter.</summary>
public partial class OrnateFrame : Control
{
    public const int Edge = 8;
    const int Width = 320, Height = 88;
    readonly Texture2D _picture = Assets.Texture("screen/fight_panel.png");

    public float Dot => Size.X / Width;

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        // rings and shafts of the columns from top to bottom; only the shafts give way
        (int From, int To, bool Shaft)[] rows = [(0, 15, false), (15, 40, true), (40, 47, false), (47, 72, true), (72, Height, false)];
        int shafts = rows.Where(r => r.Shaft).Sum(r => r.To - r.From);
        float shorter = (Size.Y / Dot - (Height - shafts)) / shafts, y = 0;
        foreach (var (from, to, shaft) in rows)
        {
            float high = (to - from) * (shaft ? shorter : 1) * Dot;
            DrawTextureRectRegion(_picture, new Rect2(0, y, Size.X, high), new Rect2(0, from, Width, to - from));
            y += high;
        }
    }
}

/// <summary>0x06043BC8: one after the other shows his way of fighting, then his record, and a text tells what became of him.</summary>
public partial class EpilogueScreen(GameTables tables, SaveData save, int ending) : MapWindows
{
    public EpilogueScreen() : this(null!, null!, 0) { }

    /// <summary>The texts are kept as those of this scenario.</summary>
    const int TextsOf = 102;
    const int Music = 27, Kills = 10, Defeats = 11, Dot = Side / Letters.Dots;
    const int BeforePose = 0x16, AfterPage = 0x78 + 2, PicturesPerLetter = 4;
    const float FaceColumn = 8, FaceFoot = 16;

    readonly Texts _texts = new(tables, TextsOf);
    readonly FightScreen _scene = new(tables, new Figures(tables), new Texts(tables, TextsOf));
    readonly LivingFace _face = new() { Visible = false };
    readonly Label _told = Skin.Label("", null, OrderWindows.LargeText);
    readonly ColorRect _dark = new() { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>The faces are those of the scene that was shown before; an ending without one takes them from the texts' scenario.</summary>
    int LastScene => ScenarioEnd.EndingScene(tables, ending) ?? TextsOf;

    public override void _Ready()
    {
        AddChild(_scene);
        var panel = new OrnateFrame();
        AddChild(panel);
        base._Ready();
        const float higher = 20;                // over the scene's lowest edge, where nobody stands
        (panel.Position, panel.Size) = (_scene.PanelBox.Position - new Vector2(0, higher), _scene.PanelBox.Size + new Vector2(0, higher));
        AddChild(_face);
        AddChild(_told);
        AddChild(_dark);
        _dark.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        // four lines are the most there are; like everywhere in the PC version they keep a little away from the frame
        const float lines = 4, room = 16;
        float margin = OrnateFrame.Edge * panel.Dot + room;
        float height = panel.Size.Y - 2 * margin;
        _told.AddThemeConstantOverride("line_spacing", (int)(height / lines - Skin.Font.GetHeight(OrderWindows.LargeText)));
        _told.Position = new Vector2(5 * Side, panel.Position.Y + margin);
    }

    public async Task Run()
    {
        Sounds.Music(Music);
        foreach (var role in Epilogue.RolesOf(tables, ending))
        {
            await Appear(role);
            foreach (int line in Epilogue.Lines(tables, save, ending, role))
                foreach (string page in _texts.Pages("briefing", line))
                    await Tell(page);
            await Fade(true);
            Leave();
            await Pictures(2);
        }
    }

    /// <summary>0x06043920.</summary>
    async Task Appear(EpilogueRole role)
    {
        var fight = Epilogue.FightOf(tables, save, role);
        var hero = save.Hero(role.UnitId);
        var unit = new Unit { Id = role.UnitId };
        unit[0].Class = hero.Class;
        _scene.Stand(fight, unit[0]);
        await Fade(false);
        await Pictures(BeforePose);
        for (int i = Epilogue.StepsOf(tables, fight); i > 0; i--)
            await _scene.StepOn();
        Open(15, 3, 18, 13, s => Record(s, role.UnitId), silent: true);
        _face.Show(TalkWindow.PictureOf(LastScene, role.Face), new Vector2(FaceColumn, FaceFoot - OrderWindows.RowsAbove) * Side);
    }

    /// <summary>0x060437D4.</summary>
    void Record(Sheet s, int id)
    {
        // the original's columns begin and end at the frame; the PC version leaves a tile, as in its other windows
        const int Left = 2, Right = 15;
        const int A = 1, T = 2, D = 3, F = 4, M = 5, P = 6, V = 7, L = 10;
        var hero = save.Hero(id);
        s.Write(_texts.Name(id), Left, 1);
        s.Write(_texts.Class(hero.Class), Left, 3);
        foreach (var (column, row, first, second, ink, value) in new[]
        {
            (Left, 5.2f, A, T, Letters.Ink.Yellow, hero.At), (Left + 7, 5.2f, L, V, Letters.Ink.Green, hero.Level),
            (Left, 6.2f, D, F, Letters.Ink.Yellow, hero.Df), (Left + 7, 6.2f, M, P, Letters.Ink.Green, hero.MaxMp),
        })
        {
            s.Signs(column, row, ink, first, second);
            s.Number(value, column + 4, row);
        }
        s.Write(_texts.System(Kills), Left + 1, 8);
        s.Write(_texts.System(Defeats), Left + 1, 10);
        s.Number(hero.Kills, Right, 9);
        s.Number(hero.Defeats, Right, 11);
    }

    async Task Tell(string page)
    {
        _told.Text = page;
        double letters = 0;
        for (_told.VisibleCharacters = 0; letters < page.Length; _told.VisibleCharacters = (int)letters)
        {
            await Pace.Frame(this);
            letters += Pace.Skipping ? page.Length : GetProcessDeltaTime() * 60 / PicturesPerLetter;
        }
        _told.VisibleCharacters = -1;
        await Pictures(AfterPage);
    }

    void Leave()
    {
        CloseAll();
        _face.Visible = false;
        _told.Text = "";
        Sounds.Silence();
    }

    Task Pictures(int n) => Pace.Seconds(this, n / 60.0);

    async Task Fade(bool on)
    {
        const double time = 8 / 60.0;
        for (double t = 0; t < time && !Pace.Skipping; t += GetProcessDeltaTime())
        {
            _dark.Color = Colors.Black with { A = (float)(on ? t / time : 1 - t / time) };
            await Pace.Frame(this);
        }
        _dark.Color = Colors.Black with { A = on ? 1 : 0 };
    }
}

/// <summary>0x06013678: the names move up at the left, at the right one portrait follows the other.</summary>
public partial class StaffRoll : WholeScreen
{
    const int Music = 23, FirstPicture = 37, Portraits = 31, Lines = 0x1370, PicturesPerLine = 3;
    const int BeforeMoving = 0x22, PerPortrait = 0x1D8, LastRest = 0x1B8;

    readonly TextureRect _portrait = new() { Position = new Vector2(Across / 2, 0) * Tile, Size = new Vector2(Across / 2f, Down) * Tile, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize };
    readonly TextureRect _names = new()
    {
        Texture = new AtlasTexture { Atlas = Assets.Texture("screen/staff.png"), Region = new Rect2(0, 0, 16 * Letters.Dots, Down * Letters.Dots) },
        TextureFilter = TextureFilterEnum.Nearest, Position = new Vector2(2, 0) * Tile, Size = new Vector2(16, Down) * Tile,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
    };
    double _moved = -1;

    public override void _Ready()
    {
        base._Ready();
        Brightness = 0;
        Page.AddChild(_portrait);
        Page.AddChild(_names);
        Turn(0);
    }

    void Turn(int n) => _portrait.Texture = Assets.Texture($"backdrops/{FirstPicture + n:D2}.png");

    public override void _Process(double delta)
    {
        if (_moved < 0)
            return;
        _moved = Math.Min(_moved + delta * 60 / PicturesPerLine * (Pace.Skipping ? 8 : 1), Lines);
        ((AtlasTexture)_names.Texture).Region = new Rect2(0, (int)_moved, 16 * Letters.Dots, Down * Letters.Dots);
    }

    public async Task Run()
    {
        Sounds.Music(Music);
        await Lighten(2);
        await Pictures(BeforeMoving);
        _moved = 0;
        for (int i = 1; i < Portraits; i++)
        {
            await Pictures(PerPortrait);
            Turn(i);
        }
        await Pictures(LastRest);
        Sounds.EndMusic();
        await Darken(2);
    }
}

/// <summary>0x06013350: "Das Ende", then a picture by the ending.</summary>
public partial class TheEnd(int ending) : WholeScreen("36")
{
    public TheEnd() : this(Epilogue.FirstEnding) { }

    const int FirstPicture = 6, Rest = 0x4B2;
    static readonly int[] PictureOf = [2, 2, 2, 2, 0, 3, 0, 1, 0, 0, 3, 0, 3, 1, 2];

    public async Task Run()
    {
        await Lighten(4);
        await Pictures(Rest);
        await Darken(4);
        Backdrop = $"{FirstPicture + PictureOf[ending - Epilogue.FirstEnding]:D2}";
        await Lighten(4);
        var reader = new Reader { AlsoCancel = true };
        AddChild(reader);
        if (!Pace.Automatic)
            await reader.Done;
        reader.QueueFree();
        await Darken(4);
    }
}
