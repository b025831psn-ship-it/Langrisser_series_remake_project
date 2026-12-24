namespace Langrisser.Game;

/// <summary>
/// The spells or monsters somebody can call (0x06039C28, 0x0603A084): five names on a page, and in a second window what the one
/// under the pointer costs of the MP that are left.
/// </summary>
public partial class SpellList(Texts texts, IReadOnlyList<SpellList.Line> lines, int mp, bool mute) : MapWindows
{
    public readonly record struct Line(string Name, int Mp);

    public SpellList() : this(null!, [], 0, false) { }

    /// <summary>The line that was chosen, or <see cref="Sheet.Cancelled"/>.</summary>
    public async Task<int> Run()
    {
        const int perPage = 5, step = 2, arrows = 18, muted = 100, tooFew = 48;
        var names = Open(7, 4, 20, 12, s =>
        {
            for (int i = 0; i < perPage && s.First + i < lines.Count; i++)
                s.Write(lines[s.First + i].Name, 2, 1 + step * i);
            s.Arrows(arrows);
        });
        var cost = Open(18, 15, 9, 4, s =>
        {
            s.TallNumber(lines[names.At].Mp, 3, 1);
            s.Sign(Letters.Slash, 4, 2);
            s.Number(mp, 7, 2);
        });
        int line = 0;
        while ((line = await names.Choose(new(1, 1, lines.Count, step, perPage) { Moved = _ => cost.Fresh() }, line)) != Sheet.Cancelled
               && (mute || lines[line].Mp > mp))
        {
            var why = Open(16, 10, 20, 4, s => s.Line(texts.System(mute ? muted : tooFew), 1));
            await Button();
            why.QueueFree();
        }
        return line;
    }
}
