using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>0x0601F988: before a scenario the hero goes over the world map, then the map darkens and the story is told on it.</summary>
public partial class StoryScreen(Battle battle, int fromMap, Figures figures, Texts texts) : WholeScreen("worldmap")
{
    public StoryScreen() : this(null!, 0, null!, null!) { }

    const int MapSide = 512, MapTop = 32, Top = 5;      // dots; tiles of the text's window
    /// <summary>As large as in the original: there is no window here that could get narrow (the user's wish, 2026-12-25).</summary>
    const int LetterSize = 16 * Dot;
    readonly Control _paper = new() { MouseFilter = MouseFilterEnum.Ignore, ClipContents = true };
    readonly Control _over = new() { MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Nearest };
    readonly ColorRect _shadow = new() { MouseFilter = MouseFilterEnum.Ignore, Color = Colors.Black };
    readonly TextureRect _map = new()
    {
        Texture = Assets.Texture("backdrops/worldmap.png"), Size = new Vector2(MapSide, MapSide) * Dot, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    /// <summary>A line of 0x06071FEC: between two maps, how far the world map is moved and where the way begins and ends.</summary>
    readonly record struct Route(Vector2 Map, Vector2 From, Vector2 To)
    {
        public static Route Of(GameTables t, int from, int to)
        {
            const int size = 8;
            int table = t.At(0x06071FEC), routes = t.IsFirst ? 20 : 52;
            const float wide = 320 / 255f, scrolled = 2 * wide;
            var lines = Enumerable.Range(0, routes).Select(i => table + size * i).ToList();
            int line = lines.Find(a => t.U8(a) == from && t.U8(a + 1) == to);
            bool walks = line != 0;
            if (!walks)
                line = lines.Find(a => t.U8(a) == to);
            if (line == 0)
                line = table;
            Vector2 map = new((int)(t.U8(line + 2) * scrolled), t.U8(line + 3) * 0x440 / 1024 * 2),
                start = new((int)(t.U8(line + 4) * wide), t.U8(line + 5)), end = walks ? new((int)(t.U8(line + 6) * wide), t.U8(line + 7)) : start;
            var inside = map.Clamp(new Vector2(0, MapTop), new Vector2(MapSide - Across * 8, MapSide - Down * 8 + MapTop));
            return new(inside, start + map - inside, end + map - inside);
        }
    }

    Vector2 _hero = new(-99, 0);
    Facing _facing;
    int _foot;

    public override void _Ready()
    {
        base._Ready();
        _paper.Size = _over.Size = _shadow.Size = new Vector2(Across, Down) * Tile;
        // a little larger than the paper that cuts it off, or a bright line stays at the edges on screens of other sizes
        (_shadow.Position, _shadow.Size) = (-Vector2.One * Dot, _shadow.Size + 2 * Vector2.One * Dot);
        _shadow.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Sub };
        _shadow.Visible = false;
        AddChild(_paper);
        MoveChild(_paper, 1);               // below the layer of the windows: subtracting there would make it transparent
        _paper.Position = Page.Position;
        _paper.AddChild(_map);
        _over.Draw += () =>
        {
            const int side = 24;
            var strip = figures.Strip(battle.Units[0][0], Figures.Fine);
            int dots = strip.GetHeight();
            bool turned = _facing == Facing.Left;
            var place = new Rect2((_hero - new Vector2(8, 8)) * Dot, new Vector2(turned ? -side : side, side) * Dot);
            _over.DrawTextureRectRegion(strip, place, new Rect2(dots * Figures.Frame(_facing, _foot), 0, dots, dots));
        };
        _paper.AddChild(_over);
        _paper.AddChild(_shadow);
        Scroll(new Vector2(0, MapTop));
    }

    void Scroll(Vector2 to) => _map.Position = -(to - new Vector2(0, MapTop)) * Dot;

    public async Task Run()
    {
        Sounds.Music(Sounds.MusicStory);
        await Lighten(2);
        await Travel(Route.Of(battle.Tables, fromMap, battle.Save.Map));
        await Pictures(38);
        const float half = 124 / 255f;
        _shadow.Visible = true;
        await Shadow(32, 0, half);
        await Heading();
        string number = Texts.Chapter(battle.Tables.Chapter(battle.Save.Scenario));
        var pages = texts.Pages("briefing", 1, number);
        // all pages begin at one column, so that the longest line of the story stands in the middle
        float widest = pages.Where(p => !IsTitle(p)).SelectMany(p => p.Split('\n')).Select(WidthOf).DefaultIfEmpty().Max();
        foreach (var page in pages)
            await Tell(page, (Across - widest) / 2);
        await Shadow(17, .5f, 0);
        Sounds.EndMusic();
        await Darken(4);
        while (Sounds.MusicSounds && !Pace.Skipping)
            await Pace.Frame(this);
    }

    Task Shadow(int pictures, float from, float to) => Over(pictures, t =>
    {
        float v = Mathf.Lerp(from, to, t);
        _shadow.Color = new Color(v, v, v);
    });

    /// <summary>
    /// 0x0601F3F8: the map moves two dots with every picture, both ways at once; then somebody stands, goes and stands. The
    /// times were taken from the running original, whose wait of 2 is one picture.
    /// </summary>
    async Task Travel(Route way)
    {
        const int stands = 60, walks = 64, rests = 31, perFoot = 5, perFootStanding = 30;
        var from = new Vector2(0, MapTop);
        var far = (way.Map - from).Abs();
        int steps = (int)(Math.Max(far.X, far.Y) / 2);
        await Over(steps, t => Scroll(new Vector2(Mathf.MoveToward(from.X, way.Map.X, (int)(t * steps) * 2),
            Mathf.MoveToward(from.Y, way.Map.Y, (int)(t * steps) * 2))));
        var off = way.To - way.From;
        bool goes = off != Vector2.Zero;
        _facing = !goes ? Facing.Down : Math.Abs(off.X) < Math.Abs(off.Y) ? off.Y > 0 ? Facing.Down : Facing.Up : off.X > 0 ? Facing.Right : Facing.Left;
        await Stand(stands);
        await Over(walks, t =>
        {
            _foot = (int)(t * walks / perFoot) % 2;
            _hero = way.From + off * (int)(t * walks) / walks;
            _over.QueueRedraw();
        });
        _facing = Facing.Down;
        await Stand(rests);

        Task Stand(int pictures) => Over(pictures, t =>
        {
            _foot = (int)(t * pictures / perFootStanding) % 2;
            _hero = _hero.X < -90 ? way.From : _hero;
            _over.QueueRedraw();
        });
    }

    Task Button()
    {
        var reader = new Reader { AlsoCancel = true };
        AddChild(reader);
        reader.Done.ContinueWith(_ => reader.CallDeferred(Node.MethodName.QueueFree));
        return reader.Done;
    }

    /// <summary>0x0601E9E8: the number and who will take part.</summary>
    async Task Heading()
    {
        int[] columns = [9, 12, 6, 15, 3, 18, 0, 21];
        var heading = new Control { MouseFilter = MouseFilterEnum.Ignore };
        Page.AddChild(heading);
        string title = $"시나리오  {Texts.Chapter(battle.Tables.Chapter(battle.Save.Scenario))}";
        Write(heading, title, (Across - WidthOf(title)) / 2, Top + 1, LetterSize);
        var party = battle.Units.Where(u => u.Side == 1 && u[0].Exists).ToList();
        int shown = Math.Min(party.Count, columns.Length);
        // they come to the left and the right in turn: whatever their number, together they stand in the middle
        float first = (Across - 3 * shown) / 2f - columns.Take(shown).DefaultIfEmpty().Min();
        for (int i = 0; i < shown; i++)
        {
            var icon = Skin.Picture(figures.Icon(party[i][0]), new Vector2(3, 3) * Tile);
            icon.Position = new Vector2(first + columns[i], Top + 4) * Tile;
            heading.AddChild(icon);
        }
        await Button();
        heading.QueueFree();
    }

    static bool IsTitle(string page) => page.Contains("SCENARIO");
    static float WidthOf(string line) => Skin.Font.GetStringSize(line, fontSize: LetterSize).X / Tile;

    /// <summary>
    /// 0x0601EEC8: large letters straight on the dark map, a letter every two pictures. The page with the number and the title
    /// stands in the middle as in the original.
    /// </summary>
    async Task Tell(string page, float left)
    {
        const int perLetter = 2, apart = 3;
        bool title = IsTitle(page);
        var lines = page.Split('\n').Select(l => title ? l.Trim() : l)
            .Select((l, i) => (Text: l, Label: Write(Page, "", title ? (Across - WidthOf(l)) / 2 : left, Top + apart * i, LetterSize))).ToList();
        var button = Button();
        await Pictures(4);
        double shown = 0;
        int all = lines.Sum(l => l.Text.Length);
        while (shown < all)
        {
            await Pace.Frame(this);
            shown = button.IsCompleted || Pace.Skipping ? all : shown + GetProcessDeltaTime() * 60 / perLetter;
            int visible = (int)shown;
            foreach (var (text, label) in lines)
            {
                label.Text = text[..Math.Clamp(visible, 0, text.Length)];
                visible -= text.Length;
            }
        }
        if (button.IsCompleted)
            button = Button();
        await button;
        lines.ForEach(l => l.Label.QueueFree());
        await Pictures(2);
    }
}
