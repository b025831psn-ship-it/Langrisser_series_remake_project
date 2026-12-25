using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The original's small letters and signs, tiles of 8 x 8 dots in four colours (data/screen/letters.png).</summary>
public static class Letters
{
    /// <summary>The palettes 1 to 4 of 0x06014F7C.</summary>
    public enum Ink { Green, Cyan, Orange, Yellow }

    public const int Dots = 8, Plus = 0x10, Minus = 0x11, Digits = 0x12, Acted = 0x1F, Percent = 0x21, Slash = 0x22,
        SoldierMark = 0x39, OrderMarks = 0x3B, SpellMarks = 0x7B, Turn = 0x8A, FigureHp = 0xA0;
    const int Across = 16, TilesPerInk = 256;

    static Texture2D? _sheet;
    static Texture2D Sheet => _sheet ??= Assets.Texture("screen/letters.png");

    public static Ink InkOf(Unit u) => u.Side switch { 1 => Ink.Cyan, 3 => Ink.Green, _ => Ink.Orange };

    /// <summary>`size` is that of the whole tile on the screen; the node should not smooth its pictures.</summary>
    public static void Draw(CanvasItem on, int tile, Vector2 at, float size, Ink ink, float strength = 1)
    {
        int n = (int)ink * TilesPerInk + tile;
        Rect2 place = new(at, size, size), part = new(n % Across * Dots, n / Across * Dots, Dots, Dots);
        on.DrawTextureRectRegion(Sheet, place, part, new Color(1, 1, 1, strength));
        if (on is not Overlay)
            Traces.Picture(on, Sheet, part, place, tile is >= Digits and < Digits + 10 ? $"{tile - Digits}" : "#", Traces.Kind.Sign);
    }
}

/// <summary>The original's large letters, 16 x 16 dots, as far as Korean needs them: capitals and figures.</summary>
public static class LargeLetters
{
    const int Dots = 16, Across = 16, Zero = 0x5F;
    static readonly Dictionary<char, int> Glyphs = new()
    {
        ['E'] = 0x12, ['N'] = 0x13, ['D'] = 0x14, ['S'] = 0x27, ['A'] = 0x28, ['V'] = 0x29, ['L'] = 0x2B, ['O'] = 0x2C, ['K'] = 0x33, ['Y'] = 0x35,
        ['F'] = 0x40, ['T'] = 0x6A, ['U'] = 0x6B, ['R'] = 0x6C, ['C'] = 0x6D, ['I'] = 0x6E, ['M'] = 0x6F, ['P'] = 0x71, ['H'] = 0x72, ['X'] = 0xA5,
    };
    static Texture2D? _sheet;

    /// <param name="tile">A tile's side on the screen; a letter is two tiles wide and high.</param>
    public static void Draw(CanvasItem on, string text, Vector2 at, float tile)
    {
        _sheet ??= Assets.Texture("screen/large_letters.png");
        for (int i = 0; i < text.Length; i++)
        {
            int n = char.IsAsciiDigit(text[i]) ? Zero + text[i] - '0' : Glyphs.GetValueOrDefault(text[i], -1);
            if (n < 0)
                continue;
            Rect2 place = new(at + new Vector2(2 * i, 0) * tile, 2 * tile, 2 * tile), part = new(n % Across * Dots, n / Across * Dots, Dots, Dots);
            on.DrawTextureRectRegion(_sheet, place, part);
            Traces.Picture(on, _sheet, part, place, $"{text[i]}", Traces.Kind.Sign);
        }
    }
}
