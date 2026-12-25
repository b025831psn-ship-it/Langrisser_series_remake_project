using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>0x0603FC08: the bag is full and one thing has to go, the new one or something nobody wears. Nobody gets out of it.</summary>
public partial class DiscardScreen(Battle battle, AskDiscard question, Texts texts) : MapWindows
{
    public DiscardScreen() : this(null!, null!, null!) { }

    const int Full = 5, ThrowAway = 6, WhichOne = 7, Goes = 8, Gone = 9, Yes = 2, No = 3, Sure = 101, PerPage = 5;

    int ItemOf(int row) => question.Rows[row] is >= 0 and var place ? battle.Save.Bag[place].Item : question.Item;

    /// <summary>The row of what is thrown away.</summary>
    public async Task<int> Run()
    {
        await Tell(7, 9, 26, texts.System(Full), texts.System(ThrowAway));
        await Tell(4, 3, 32, texts.System(WhichOne));
        var list = Open(5, 8, 30, 12, DrawList);
        var lines = new Sheet.Lines(1, 1, question.Rows.Count, PerPage: PerPage)
        {
            Explain = i => Tell(3, 8, 34, [.. Enumerable.Range(0, 3).Select(n => texts.About(ItemOf(i)).Split('\n').ElementAtOrDefault(n) ?? "")]),
        };
        int row = 0;
        while (true)
        {
            int answer = await list.Choose(lines, row);
            row = list.At;
            if (answer < 0)
                Sounds.Effect(Sounds.Mistake);
            else if (await Agrees(texts.Item(ItemOf(row))))
                break;
        }
        list.QueueFree();
        await Tell(4, 11, 32, Texts.Fill(texts.System(Gone), texts.Item(ItemOf(row))));
        return row;
    }

    async Task Tell(int column, int row, int across, params string[] lines)
    {
        var box = Open(column, row, across, 2 * lines.Length + 2, s =>
        {
            for (int i = 0; i < lines.Length; i++)
                if (lines.Length == 1)
                    s.Line(lines[i], 1);
                else
                    s.Write(lines[i], Sheet.Margin, 1 + 2 * i, Skin.Fitting(lines[i], (across - 2 * Sheet.Margin) * s.Side, Sheet.Large) is var fits && fits < Sheet.Large ? fits : 0);
        });
        await Button();
        box.QueueFree();
    }

    void DrawList(Sheet s)
    {
        for (int i = 0; i < PerPage && s.First + i < question.Rows.Count; i++)
        {
            int item = ItemOf(s.First + i), y = 1 + 2 * i;
            s.Thing(item, 2, y);
            s.Write(texts.Item(item), 4.5f, y);
            s.Price(Trade.ItemPrice(battle, item), 28, y + .5f);
        }
        s.Arrows(22);
    }

    /// <summary>0x0603F27C: "no" is the first thing under the pointer.</summary>
    async Task<bool> Agrees(string item)
    {
        var text = Open(3, 6, 34, 8, s =>
        {
            s.Write(Texts.Fill(texts.System(Goes), item), Sheet.Margin, 1);
            s.Write(texts.System(Sure), Sheet.Margin, 3);
        }, silent: true);
        string[] answers = [texts.System(Yes), texts.System(No)];
        var menu = Open(26, 11, 10, 6, s =>
        {
            for (int i = 0; i < answers.Length; i++)
                s.Write(answers[i], s.MiddleFor(answers), 1 + 2 * i);
        });
        int answer = await menu.Choose(new(menu.MiddleFor(answers) - 1, 1, answers.Length), start: 1);
        text.QueueFree();
        menu.QueueFree();
        return answer == 0;
    }
}
