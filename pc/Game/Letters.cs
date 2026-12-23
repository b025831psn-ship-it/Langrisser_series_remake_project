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
    public static void Draw(CanvasItem on, int tile, Vector2 at, float size, Ink ink)
    {
        int n = (int)ink * TilesPerInk + tile;
        on.DrawTextureRectRegion(Sheet, new Rect2(at, size, size), new Rect2(n % Across * Dots, n / Across * Dots, Dots, Dots));
    }
}
