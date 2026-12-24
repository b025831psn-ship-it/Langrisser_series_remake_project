using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// The windows of the map as the original lays them out, in tiles of 8 dots on a screen of 40 x 28 tiles. A dot is as large
/// as in the window frames, so the wide screen holds as many tiles across, but fewer down: windows move up by as much.
/// </summary>
public static class OrderWindows
{
    public const int Across = 40, LargeText = 64;
    const int Dot = 5;
    public const int Tile = Letters.Dots * Dot;
    /// <summary>The rows of tiles that lie above the wide screen.</summary>
    public const float RowsAbove = 2.75f;

    /// <summary>A window at a place of the original's screen, but never over the status bar.</summary>
    public static void Place(Control window, int column, int row, int across, float down)
    {
        var screen = window.GetViewportRect().Size;
        var size = new Vector2(across * Tile, down * Tile);
        window.CustomMinimumSize = size;
        window.Size = size;
        window.Position = new Vector2(MathF.Round((screen.X - Across * Tile) / 2) + column * Tile,
            Math.Max(0, Math.Min((row - RowsAbove) * Tile, screen.Y - StatusBar.Height - 10 - size.Y)));
    }

    /// <summary>A menu in large letters, a line every three tiles (0x0603956C and its like).</summary>
    /// <param name="top">It may not begin higher, in pixels, but still ends above the status bar.</param>
    public static async Task<int> Ask(Windows windows, IReadOnlyList<string> lines, int column, int row, int across, int start = 0, float top = 0)
    {
        var menu = new Menu([.. lines.Select(l => new Choice(l))], "", start: start, large: true);
        windows.Layer.AddChild(Skin.Covering(menu));
        Place(menu, column, row, across, 3 * lines.Count + 1);
        if (menu.Position.Y < top)
        {
            menu.Lower(menu.Position.Y + menu.Size.Y - top);
            menu.Position = new Vector2(menu.Position.X, top);
        }
        menu.Center();
        Sounds.Effect(Sounds.Opened);
        int answer = await windows.AnswerOf(menu, lines[0]);
        menu.QueueFree();
        return answer;
    }

    /// <summary>"Yes" and "no" beside what somebody says (0x0603D134); 0 is yes.</summary>
    /// <param name="at">Its upper left corner; without it four tiles above the talk, whose edge it hides, near its right end.</param>
    public static async Task<int> AskYesNo(Windows windows, Texts texts, TalkWindow talk, Vector2? at = null)
    {
        string yes = texts.System(2), no = texts.System(3);
        var menu = new Menu([new(yes), new(no)], "", mayCancel: false, large: true, tight: true);
        talk.Layer.AddChild(Skin.Covering(menu));
        Place(menu, 27, 9, 9, 6);
        menu.Indent();
        menu.Position = at ?? talk.Corner + new Vector2(27 - 4, 9 - 13) * Tile;
        Sounds.Effect(Sounds.Opened);
        int answer = await windows.AnswerOf(menu, "");
        menu.QueueFree();
        return answer;
    }

    /// <summary>Three answers where the talk was, the line under the pointer is the answer (0x0603CFF0).</summary>
    public static async Task<int> AskOfThree(Windows windows, IReadOnlyList<string> lines, Vector2? at = null)
    {
        var menu = new Menu([.. lines.Select(l => new Choice(l))], "", mayCancel: false, large: true);
        windows.AddChild(menu);
        Place(menu, 4, 28, 33, 3 * lines.Count + 1);
        menu.Position = at ?? menu.Position;
        menu.Indent();
        Sounds.Effect(Sounds.Opened);
        int answer = await windows.AnswerOf(menu, lines[0]);
        menu.QueueFree();
        return answer;
    }

    /// <summary>A line of text for a window so many tiles wide, a little away from its left edge like all others (<see cref="Sheet.Margin"/>).</summary>
    public static MarginContainer Line(string text, int across, int tile = Tile)
    {
        var label = Skin.Label(text, null, Skin.Fitting(text, (across - 2) * tile, LargeText));
        label.VerticalAlignment = VerticalAlignment.Center;
        float wide = Skin.Font.GetStringSize(text, fontSize: label.GetThemeFontSize("font_size")).X / tile;
        var room = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        room.AddThemeConstantOverride("margin_left",
            (int)(Mathf.Clamp((across - wide) / 2, 1, Sheet.Margin) * tile - Skin.Window(WindowColour.Player).ContentMarginLeft));
        room.AddChild(label);
        return room;
    }

    /// <summary>A line of text at a place of the original's screen that waits for a button.</summary>
    public static async Task Tell(Windows windows, string text, int column, int row, int across)
    {
        var box = Skin.Covering(Skin.Panel(WindowColour.Player));
        box.AddChild(Line(text, across));
        windows.Layer.AddChild(box);
        Place(box, column, row, across, 4);
        Sounds.Effect(Sounds.Opened);
        var reader = new Reader { AlsoCancel = true };
        windows.AddChild(reader);
        await reader.Done;
        Sounds.Effect(Sounds.Decide);
        reader.QueueFree();
        box.QueueFree();
    }

    /// <summary>A line of text along the bottom that waits for a button (0x060396C0 and its like). True if it was the one that takes back.</summary>
    public static async Task<bool> Say(Windows windows, string text, WindowColour colour, int column, int across)
    {
        // half a tile lower than the original's, or it would come too close to the values above it on this lower screen
        const int row = 17;
        const float down = 3.5f;
        var box = Skin.Covering(Skin.Panel(colour));
        box.AddChild(Line(text, across));
        windows.Layer.AddChild(box);
        Place(box, column, row, across, down);
        Sounds.Effect(Sounds.Opened);
        var reader = new Reader { AlsoCancel = true };
        windows.AddChild(reader);
        await reader.Done;
        reader.QueueFree();
        box.QueueFree();
        return reader.Cancelled;
    }
}

/// <summary>Portrait, name and all values of a commander (0x06038D04).</summary>
public partial class CommanderWindow(Battle battle, Unit unit, Texts texts) : Control
{
    public CommanderWindow() : this(null!, null!, null!) { }

    /// <summary>Where the soldiers' orders may begin: they hide no more of the face's frame than its lowest tile, as in the original.</summary>
    public const float FaceEnds = (4 - 1 - OrderWindows.RowsAbove) * Tile + FaceSide - Tile;

    /// <summary>Its upper left corner; without it the original's place on the map.</summary>
    public Vector2? At { get; init; }
    /// <summary>Whose portraits are loaded, if not the running scenario's.</summary>
    public int? Faces { get; init; }

    const int Tile = 40, Across = 24, Down = 13;
    /// <summary>The values stand a little further in than in the original, as the names do.</summary>
    const float Inset = 1;
    /// <summary>A little smaller than the original's 8 tiles, so that the face stays clear of the values (the user's wish, 2026-12-24).</summary>
    const int FaceSide = 256;
    /// <summary>The three names begin close under the frame and end where the face does, clear of the values too.</summary>
    const int NamesTop = 28, NamesStep = 68;
    /// <summary>The things are higher than the letters beside them, but do not touch the name above.</summary>
    const int ThingsTop = 166;
    readonly Texture2D _cells = Assets.Texture("screen/cells.png");
    readonly PanelContainer _box = Skin.Covering(Skin.Panel(MapScene.SideOf(unit)));
    readonly Control _signs = new() { MouseFilter = MouseFilterEnum.Ignore };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_box);
        OrderWindows.Place(_box, 14, 4, Across, Down);
        _box.Position = At ?? _box.Position;
        _signs.Position = _box.Position;
        _signs.TextureFilter = TextureFilterEnum.Nearest;
        _signs.Draw += Values;
        AddChild(_signs);
        var place = new Rect2(_box.Position - new Vector2(Tile, Tile), FaceSide, FaceSide);
        Skin.AddPortrait(this, TalkWindow.PictureOf(Faces ?? battle.Save.Scenario, unit.Face << 8 | unit.SmallFace), place);
    }

    void Values()
    {
        var t = battle.Tables;
        var leader = unit[0];
        // Korean names are shorter than the original's: they stand a little away from the portrait
        const float from = 7.1f, to = 23;
        Named(texts.Name(unit.Id), from, to, 0);
        Named(texts.Class(leader.Class), from, to, 1);
        string troop = texts.Troop(t.TroopType(leader.Class));
        int[] items = [.. new[] { unit.Item1, unit.Item2 }.Where(i => i != 0)];
        const float gap = 1, icon = 2;
        float word = Skin.Font.GetStringSize(troop, fontSize: OrderWindows.LargeText).X / Tile;
        Named(troop, from, to, 2);
        for (int i = 0; i < items.Length; i++)
            Item(items[i], from + word + gap + i * (gap + icon));

        var v = Combat.Values(battle, leader, new Cell(leader.X, leader.Y));
        Signs(3, 7, Letters.Ink.Green, 10, 7);
        Number(unit.Level, 6, 7);
        StatusBar.DrawGauge(_signs, _cells, unit, t.ExpNeeded(leader.Class), new Vector2(10 + Inset, 7) * Tile, Tile);
        Signs(3, 8, Letters.Ink.Yellow, 1, 2);
        Number(v.At, 6, 8);
        Signs(10, 8, Letters.Ink.Green, 5, 6);
        Number(unit.Mp, 13, 8);
        Signs(15, 8, Letters.Ink.Green, Letters.Slash);
        Number(unit.MaxMp, 16, 8);
        Signs(3, 9, Letters.Ink.Yellow, 3, 4);
        Number(v.Df, 6, 9);
        Signs(10, 9, Letters.Ink.Green, 5, 7);
        Number(unit.Move + t.ItemEffect(unit, 2) + (unit.Status.HasFlag(UnitStatus.Quick) ? 3 : 0), 13, 9);
        Write("지휘 범위", 3 + Inset, 10, Skin.TextSize);
        Write("수정치", 10 + Inset, 10, Skin.TextSize);
        int range = (unit.CommandRange != 0 ? unit.CommandRange + 1 : 0) + t.ItemEffect(unit, 3);
        Number(Math.Max(0, range - 1), 6, 11);
        Signs(10, 11, Letters.Ink.Yellow, 1);
        Signs(11, 11, Letters.Ink.Green, Letters.Plus);
        Number(unit.ABonus + t.ItemEffect(unit, 4), 12, 11, zeros: true);
        Signs(15, 11, Letters.Ink.Yellow, 3);
        Signs(16, 11, Letters.Ink.Green, Letters.Plus);
        Number(unit.DBonus + t.ItemEffect(unit, 5), 17, 11, zeros: true);
    }

    void Signs(int x, int y, Letters.Ink ink, params int[] tiles)
    {
        for (int i = 0; i < tiles.Length; i++)
            Letters.Draw(_signs, tiles[i], new Vector2(x + i + Inset, y) * Tile, Tile, ink);
    }

    void Number(int n, int x, int y, bool zeros = false)
    {
        if (n >= 10 || zeros)
            Signs(x, y, Letters.Ink.Green, Letters.Digits + n / 10 % 10);
        Signs(x + 1, y, Letters.Ink.Green, Letters.Digits + n % 10);
    }

    void Named(string text, float from, float to, int line)
    {
        int size = Skin.Fitting(text, (to - from) * Tile, OrderWindows.LargeText);
        Write(text, from, (NamesTop + line * NamesStep + (OrderWindows.LargeText - size) / 2f) / Tile, size);
    }

    void Write(string text, float x, float y, int size)
    {
        var at = new Vector2(x, y) * Tile + new Vector2(0, size * .84f + 2);
        Skin.Write(_signs, at, text, size);
    }

    void Item(int item, float x)
    {
        var (picture, place) = (Assets.Texture(Sheet.PictureOf(item)), new Rect2(x * Tile, ThingsTop, 2 * Tile, 2 * Tile));
        _signs.DrawTextureRect(picture, place, false);
        Traces.Picture(_signs, picture, new Rect2(Vector2.Zero, picture.GetSize()), place, "thing");
    }
}
