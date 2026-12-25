using System.Text.Json;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>16 colours of the original, by their address in its program.</summary>
public readonly record struct Colours(int Address)
{
    /// <summary>The first 16 of them all; an address counts from here in both games.</summary>
    const int First = 0x060706DC;
    public static Colours OfUnits(int bank) => new(0x060706FC + 32 * (bank - 7));
    /// <summary>Weapons and explosions, 0 to 2.</summary>
    public static Colours OfFight(int n) => new(0x0607079C + 32 * n);
    /// <summary>One of them as the program holds it, 15 bits.</summary>
    public int In(GameTables tables, int n) => tables.U16(tables.At(First) + Address - First + 2 * n);
}

/// <summary>Which picture a figure has, and its dots: entries of IMG.DAT with 24x24 and other pieces.</summary>
public sealed class Figures(GameTables tables)
{
    const int HeroPictures = 0x060719D8, ClassPictures = 0x06071A30, WarmBank = 8, GreenBank = 7;
    /// <summary>The entry of IMG.DAT with the first class.</summary>
    int FirstEntry => tables.IsFirst ? 32 : 30;
    /// <summary>Weapons and explosions of the fights.</summary>
    public int Weapons => tables.IsFirst ? 202 : 229;
    readonly int[] _warmHeroes = tables.IsFirst ? [5, 8] : [3, 10, 13, 14, 15, 16, 20];

    /// <summary>
    /// The user's choice (2026-12-23): the 48x48 dots of the Korean PC release, which redraw the same pictures with the same
    /// 16 colours. False brings the Saturn's 24x24 dots back.
    /// </summary>
    public static bool Fine { get; set; } = true;
    /// <summary>Where the PC release's sheets have the six frames, and other pieces by "entry:tile:width:height".</summary>
    static readonly Vector2I[] FineFrames = [new(0, 0), new(64, 0), new(0, 64), new(64, 64), new(128, 64), new(192, 64)];
    static readonly OfGame<Dictionary<string, int[]>> FinePieces = new(() =>
        Assets.Exists("units/pieces.json") ? Assets.Json<Dictionary<string, int[]>>("units/pieces.json") : []);
    const int FrameTiles = 9, Side = 24;

    readonly Dictionary<int, byte[]> _files = [], _sheets = [];
    readonly Dictionary<(int, int, int, int, Colours, bool), ImageTexture> _pieces = [];
    readonly Dictionary<(int, Colours, bool), ImageTexture> _strips = [];

    /// <summary>0x0601C154: heroes have pictures of their own for some classes, everyone else has that of the class.</summary>
    public (int Entry, Colours Colours) Of(int unitId, int cls, bool commander)
    {
        int hero = !commander ? 0 : unitId > 200 ? unitId - 200 : unitId;
        if (hero > 0 && hero <= (tables.IsFirst ? 10 : 21))          // II has pictures for two more than its table of heroes
            for (int p = tables.Pointer(tables.At(HeroPictures) + 4 * hero); tables.U16(p) != 0xFFFF; p += 4)
                if (tables.U16(p) == cls)
                    return (FirstEntry + tables.U16(p + 2), Colours.OfUnits(_warmHeroes.Contains(hero) ? WarmBank : GreenBank));
        int v = tables.U16(tables.At(ClassPictures) + 2 * cls);
        return (FirstEntry + (v & 0xFF), Colours.OfUnits(v >> 8));
    }

    public (int Entry, Colours Colours) Of(Member m) => Of(m.Unit.Id, m.Class, m.IsCommander);

    byte[] Load(int entry)
    {
        if (!_files.TryGetValue(entry, out var data))
            _files[entry] = data = File.ReadAllBytes(Assets.File($"original/figures/{entry:D3}.bin"));
        return data;
    }

    Color[] Palette(int entry, Colours colours)
    {
        var data = Load(entry);
        bool own = data[1] > 0;             // a few pictures bring their colours along
        var result = new Color[16];
        for (int i = 1; i < 16; i++)
        {
            int v = own ? data[2 + 2 * i] << 8 | data[3 + 2 * i] : colours.In(tables, i);
            result[i] = Color.Color8((byte)((v & 31) << 3), (byte)((v >> 5 & 31) << 3), (byte)((v >> 10 & 31) << 3));
        }
        return result;
    }

    /// <summary>Dots from a tile (32 bytes) on, in rows of the piece's width.</summary>
    void Paint(Image image, int x0, int entry, int tile, int width, int height, Color[] palette)
    {
        var data = Load(entry);
        int start = 4 + 32 * data[1] + 32 * tile;
        for (int i = 0; i < width * height && start + i / 2 < data.Length; i++)
        {
            int c = data[start + i / 2] >> (i % 2 == 0 ? 4 : 0) & 15;
            if (c != 0)
                image.SetPixel(x0 + i % width, i / width, palette[c]);
        }
    }

    /// <summary>The same piece in twice as many dots, if the PC release has it.</summary>
    Image? PaintFine(int entry, int tile, int width, int height, Color[] palette)
    {
        Vector2I at;
        if (tile % FrameTiles == 0 && tile / FrameTiles < FineFrames.Length && (width, height) == (Side, Side))
            at = FineFrames[tile / FrameTiles];
        else if (FinePieces.Value.TryGetValue($"{entry}:{tile}:{width}:{height}", out var place))
            at = new(place[0], place[1]);
        else
            return null;
        if (!_sheets.TryGetValue(entry, out var data))
        {
            if (!Assets.Exists($"units/{entry:D3}.bin"))
                return null;
            _sheets[entry] = data = File.ReadAllBytes(Assets.File($"units/{entry:D3}.bin"));
        }
        const int header = 4;
        int across = data[0] << 8 | data[1], down = data[2] << 8 | data[3];
        var image = Image.CreateEmpty(2 * width, 2 * height, false, Image.Format.Rgba8);
        for (int y = 0; y < 2 * height && at.Y + y < down; y++)
            for (int x = 0; x < 2 * width && at.X + x < across; x++)
                if (data[header + (at.Y + y) * across + at.X + x] is > 0 and var c)
                    image.SetPixel(x, y, palette[c]);
        return image;
    }

    /// <summary>Width and height are the original's; the picture may have twice as many dots.</summary>
    public ImageTexture Piece(int entry, int tile, int width, int height, Colours colours)
    {
        var key = (entry, tile, width, height, colours, Fine);
        if (!_pieces.TryGetValue(key, out var t))
        {
            var palette = Palette(entry, colours);
            var image = Fine ? PaintFine(entry, tile, width, height, palette) : null;
            if (image == null)
            {
                image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
                Paint(image, 0, entry, tile, width, height, palette);
            }
            _pieces[key] = t = ImageTexture.CreateFromImage(image);
        }
        return t;
    }

    /// <summary>Six frames in a row: side, front, back, two steps each. Each is 24 dots wide, or 48 in the PC release's.</summary>
    public ImageTexture Strip(Member m, bool fine) => Strip(Of(m), fine);

    ImageTexture Strip((int Entry, Colours Colours) look, bool fine)
    {
        if (!_strips.TryGetValue((look.Entry, look.Colours, fine), out var t))
        {
            var palette = Palette(look.Entry, look.Colours);
            var image = Image.CreateEmpty(6 * Side, Side, false, Image.Format.Rgba8);
            for (int k = 0; k < 6; k++)
                Paint(image, Side * k, look.Entry, FrameTiles * k, Side, Side, palette);
            if (fine)
            {
                image.Resize(12 * Side, 2 * Side, Image.Interpolation.Nearest);
                for (int k = 0; k < 6; k++)
                    if (PaintFine(look.Entry, FrameTiles * k, Side, Side, palette) is { } frame)
                        image.BlitRect(frame, new Rect2I(0, 0, 2 * Side, 2 * Side), new Vector2I(2 * Side * k, 0));
            }
            _strips[(look.Entry, look.Colours, fine)] = t = ImageTexture.CreateFromImage(image);
        }
        return t;
    }

    public static int Frame(Facing facing, int step) =>
        step + facing switch { Facing.Down => 2, Facing.Up => 4, _ => 0 };

    /// <summary>One frame, for menus.</summary>
    public AtlasTexture Icon(Member m, Facing facing = Facing.Down) => Icon(Strip(m, Fine), facing);

    /// <summary>A soldier who is not hired yet.</summary>
    public AtlasTexture Icon(int soldierClass, Facing facing) => Icon(Strip(Of(0, soldierClass, commander: false), Fine), facing);

    /// <summary>A hero as he would look in another class.</summary>
    public AtlasTexture Icon(int unitId, int cls) => Icon(Strip(Of(unitId, cls, commander: true), Fine), Facing.Right);

    static AtlasTexture Icon(ImageTexture strip, Facing facing)
    {
        int side = strip.GetHeight();
        return new() { Atlas = strip, Region = new Rect2(side * Frame(facing, 0), 0, side, side) };
    }
}
