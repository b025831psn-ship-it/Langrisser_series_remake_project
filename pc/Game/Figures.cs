using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>16 colours of the original, by their address in its program.</summary>
public readonly record struct Colours(int Address)
{
    public static Colours OfUnits(int bank) => new(0x060706FC + 32 * (bank - 7));
    /// <summary>Weapons and explosions, 0 to 2.</summary>
    public static Colours OfFight(int n) => new(0x0607079C + 32 * n);
}

/// <summary>Which picture a figure has, and its dots: entries of IMG.DAT with 24x24 and other pieces.</summary>
public sealed class Figures(GameTables tables)
{
    const int HeroPictures = 0x060719D8, ClassPictures = 0x06071A30, FirstEntry = 30, WarmBank = 8, GreenBank = 7;
    /// <summary>Weapons and explosions of the fights.</summary>
    public const int Weapons = 229;
    static readonly int[] WarmHeroes = [3, 10, 13, 14, 15, 16, 20];

    readonly Dictionary<int, byte[]> _files = [];
    readonly Dictionary<(int, int, int, int, Colours), ImageTexture> _pieces = [];
    readonly Dictionary<(int, Colours), ImageTexture> _strips = [];

    /// <summary>0x0601C154: heroes have pictures of their own for some classes, everyone else has that of the class.</summary>
    public (int Entry, Colours Colours) Of(int unitId, int cls, bool commander)
    {
        int hero = !commander ? 0 : unitId > 200 ? unitId - 200 : unitId;
        if (hero is > 0 and <= 21)
            for (int p = (int)tables.U32(HeroPictures + 4 * hero); tables.U16(p) != 0xFFFF; p += 4)
                if (tables.U16(p) == cls)
                    return (FirstEntry + tables.U16(p + 2), Colours.OfUnits(WarmHeroes.Contains(hero) ? WarmBank : GreenBank));
        int v = tables.U16(ClassPictures + 2 * cls);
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
            int v = own ? data[2 + 2 * i] << 8 | data[3 + 2 * i] : tables.U16(colours.Address + 2 * i);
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

    public ImageTexture Piece(int entry, int tile, int width, int height, Colours colours)
    {
        var key = (entry, tile, width, height, colours);
        if (!_pieces.TryGetValue(key, out var t))
        {
            var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
            Paint(image, 0, entry, tile, width, height, Palette(entry, colours));
            _pieces[key] = t = ImageTexture.CreateFromImage(image);
        }
        return t;
    }

    /// <summary>Six 24x24 frames in a row: side, front, back, two steps each.</summary>
    public ImageTexture Strip(Member m) => Strip(Of(m));

    public ImageTexture Strip((int Entry, Colours Colours) look)
    {
        if (!_strips.TryGetValue(look, out var t))
        {
            var image = Image.CreateEmpty(144, 24, false, Image.Format.Rgba8);
            for (int k = 0; k < 6; k++)
                Paint(image, 24 * k, look.Entry, 9 * k, 24, 24, Palette(look.Entry, look.Colours));
            _strips[look] = t = ImageTexture.CreateFromImage(image);
        }
        return t;
    }

    public static int Frame(Facing facing, int step) =>
        step + facing switch { Facing.Down => 2, Facing.Up => 4, _ => 0 };

    /// <summary>One frame enlarged, for menus.</summary>
    public AtlasTexture Icon(Member m) =>
        new() { Atlas = Strip(m), Region = new Rect2(24 * Frame(Facing.Down, 0), 0, 24, 24) };
}
