using Godot;

namespace Langrisser.Game;

/// <summary>
/// For checks only: where everything that is written lies on the screen, so that <see cref="Measure"/> can see whether words and
/// figures lie over each other or on a window's frame. Whatever draws letters itself tells it here.
/// </summary>
public static class Traces
{
    public enum Kind { Text, Sign, Picture }
    /// <param name="Box">Only what is seen of it, without the empty rim of its letters, in the pixels of what draws it.</param>
    public readonly record struct Mark(Kind Kind, string What, Rect2 Box);

    public static bool On { get; set; }

    static readonly Dictionary<CanvasItem, (ulong Picture, List<Mark> Marks)> Drawn = [];
    /// <summary>What is drawn now lies so much further to the right.</summary>
    static float _shift;

    /// <summary>The longest words instead of the true ones, by what they name; empty in the game.</summary>
    public static Dictionary<string, string> Longest { get; } = [];
    public static string Stretched(string kind, string word) => Longest.Count > 0 && Longest.TryGetValue(kind, out var most) ? most : word;

    public static void Shift(float by) => _shift = by;

    static void Add(CanvasItem on, Mark mark)
    {
        ulong now = Engine.GetProcessFrames();
        if (!Drawn.TryGetValue(on, out var all) || all.Picture != now)
            Drawn[on] = all = (now, []);
        mark = mark with { Box = new Rect2(mark.Box.Position + new Vector2(_shift, 0), mark.Box.Size) };
        if (!all.Marks.Contains(mark))              // it may be drawn twice for one picture
            all.Marks.Add(mark);
    }

    public static void Text(CanvasItem on, Vector2 baseline, string text, int size)
    {
        if (On && text.Trim() != "")
            Add(on, new(Kind.Text, text, Ink(text, baseline, size)));
    }

    /// <param name="from">The part of the picture that is shown.</param>
    public static void Picture(CanvasItem on, Texture2D picture, Rect2 from, Rect2 to, string what, Kind kind = Kind.Picture)
    {
        if (On && Seen(picture, from) is { } ink)
            Add(on, new(kind, what, new Rect2(to.Position + (ink.Position - from.Position) * to.Size / from.Size, ink.Size * to.Size / from.Size)));
    }

    public static IEnumerable<(CanvasItem On, Mark Mark)> All
    {
        get
        {
            foreach (var gone in Drawn.Keys.Where(k => !GodotObject.IsInstanceValid(k)).ToList())
                Drawn.Remove(gone);
            return Drawn.SelectMany(d => d.Value.Marks.Select(m => (d.Key, m)));
        }
    }

    /// <summary>What was written with these letters, as far as their dots reach.</summary>
    public static Rect2 Ink(string text, Vector2 baseline, int size)
    {
        var font = Skin.Font;
        var server = TextServerManager.GetPrimaryInterface();
        var rid = font.GetRids()[0];
        Rect2? all = null;
        for (int i = 0; i < text.Length; i++)
        {
            long glyph = server.FontGetGlyphIndex(rid, size, text[i], 0);
            var (offset, dots) = (server.FontGetGlyphOffset(rid, new Vector2I(size, 0), glyph), server.FontGetGlyphSize(rid, new Vector2I(size, 0), glyph));
            if (dots.X <= 0 || char.IsWhiteSpace(text[i]))
                continue;
            float x = font.GetStringSize(text[..i], fontSize: size).X;
            var box = new Rect2(baseline + new Vector2(x, 0) + offset, dots);
            all = all?.Merge(box) ?? box;
        }
        return all ?? new Rect2(baseline, Vector2.Zero);
    }

    static readonly Dictionary<(ulong, Rect2), Rect2?> Used = [];
    static readonly Dictionary<ulong, Image> Images = [];

    static Rect2? Seen(Texture2D picture, Rect2 from)
    {
        var key = (picture.GetInstanceId(), from);
        if (Used.TryGetValue(key, out var ink))
            return ink;
        if (!Images.TryGetValue(key.Item1, out var image))
            Images[key.Item1] = image = picture.GetImage();
        var part = image.GetRegion(new Rect2I((Vector2I)from.Position, (Vector2I)from.Size)).GetUsedRect();
        return Used[key] = part.Size == Vector2I.Zero ? null : new Rect2(from.Position + part.Position, part.Size);
    }
}
