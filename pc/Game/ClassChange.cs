using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// 0x06042C64, at level 10: a notice, the classes to choose from, then everything about the chosen one. Whether it is to be
/// is asked in the window for talking, by the <see cref="Director"/>. There is no way out but a new class.
/// </summary>
public partial class ClassChange(Battle battle, AskClass question, Figures figures, Texts texts) : MapWindows
{
    public ClassChange() : this(null!, null!, null!, null!) { }

    const int CanChange = 61, Title = 62, Troops = 64;
    /// <summary>Text 65, but short enough for the large letters of the original.</summary>
    const string NewSpells = "익힐 마법·소환";

    Unit Who => question.Unit;
    int ClassOf(int row) => question.Classes[row];

    public async Task Notice()
    {
        var notice = Open(8, 9, 24, 4, s => s.Line(texts.System(CanChange), 1));
        await Button();
        notice.QueueFree();
    }

    /// <summary>A line of the list that has been looked at closely, beginning with `row`.</summary>
    public async Task<int> Choose(int row)
    {
        while (true)
        {
            row = await List(row);
            if (await About(ClassOf(row)))
                return row;
        }
    }

    async Task<int> List(int row)
    {
        int count = question.Classes.Count;
        // with three classes a little closer: this screen is lower than the original's, and the window would move up under its title
        (float step, float first) = count > 2 ? (3.5f, 3f) : (4f, 3.5f);
        var list = Open(8, 6, 24, (int)(step * count) + 4, s =>
        {
            s.Write(texts.Name(Who.Id), 2, 1, colour: Skin.Yellow);
            for (int i = 0; i < count; i++)
            {
                s.Figure(figures.Icon(Who.Id, ClassOf(i)), 2, step * i + first);
                s.Write(texts.Class(ClassOf(i)), 5.5f, step * i + first + 1);
            }
        });
        var title = Open(8, 3, 16, 4, s => s.Line(texts.System(Title), 1), silent: true);
        int answer;
        while ((answer = await list.Choose(new(1, first + 1, count, Step: step), row)) < 0)
            row = list.At;
        list.QueueFree();
        title.QueueFree();
        await Pace.Pictures(this, 1);
        return answer;
    }

    // ------------------------------------------------------------ one class

    // tiles of the small letters
    const int A = 1, T = 2, D = 3, F = 4, M = 5, P = 6, V = 7;

    /// <summary>0x060427F4. False: back to the list.</summary>
    async Task<bool> About(int cls)
    {
        // this window is nearly as large as the whole screen, so its tiles are smaller than those of the others
        const int side = Sheet.Tile, column = 1, row = 3, across = 38, down = 19, face = 8;
        float left = (OrderWindows.Across * Side - OrderWindows.Across * side) / 2f / side;
        float middle = MathF.Round((GetViewportRect().Size.X - OrderWindows.Across * Side) / 2) + left * side;
        var page = new CanvasGroup { FitMargin = 40, ClearMargin = 40, Position = new Vector2(middle, 0) };
        AddChild(page);
        page.AddChild(new Sheet(column, row, across, down, s => Describe(s, cls)) { Side = side });
        page.AddChild(new Sheet(column, row - 1, face, face, _ => { }) { Side = side });
        var portrait = new Control { Position = page.Position };
        AddChild(portrait);
        Skin.AddPortrait(portrait, TalkWindow.PictureOf(battle.Save.Scenario, Who.Face << 8 | Who.SmallFace),
            new Rect2(new Vector2(column, row - 1) * side, Vector2.One * face * side));
        Sounds.Effect(Sounds.Opened);
        var reader = new Reader { AlsoCancel = true };
        AddChild(reader);
        await reader.Done;
        bool on = !reader.Cancelled;
        Sounds.Effect(on ? Sounds.Decide : Sounds.Cancel);
        reader.QueueFree();
        page.QueueFree();
        portrait.QueueFree();
        return on;
    }

    void Describe(Sheet s, int cls)
    {
        const int left = 11, values = 5, choices = 3, spells = 4, none = 255;
        var t = battle.Tables;
        s.Figure(figures.Icon(Who.Id, cls), 8, 1);
        s.Write(texts.Name(Who.Id), left + .3f, .8f, colour: Skin.Yellow);
        s.Write(texts.Class(cls), left + .3f, 2.7f);
        s.Write("지휘 범위", 27, 2, Sheet.Small);
        s.Number(t.Class(cls, 7), 33, 2);

        void Value(int column, int first, int second, Letters.Ink ink, int amount, bool plus = true)
        {
            s.Signs(left + column, values, ink, first, second);
            if (plus)
                s.Sign(Letters.Plus, left + column, values + 1);
            s.Number(amount, left + column + (plus ? 2 : 1), values + 1);
        }
        Value(0, A, T, Letters.Ink.Yellow, t.ClassAt(cls));
        Value(4, D, F, Letters.Ink.Yellow, t.ClassDf(cls));
        Value(8, M, P, Letters.Ink.Green, t.Class(cls, 10));
        Value(12, M, V, Letters.Ink.Green, t.ClassMove(cls), plus: false);
        foreach (var (y, letter, amount) in new[] { (values, A, t.Class(cls, 8)), (values + 1, D, t.Class(cls, 9)) })
        {
            s.Sign(letter, left + 15, y, Letters.Ink.Yellow);
            s.Sign(Letters.Plus, left + 16, y);
            s.Number(amount, left + 18, y);
        }

        s.Write(texts.System(Troops), 2, 7);
        s.Write(NewSpells, 21, 7);
        int more = (sbyte)t.Class(cls, 12);
        s.Sign(more < 0 ? Letters.Minus : Letters.Plus, 10, 7.5f);      // level with the words
        s.Sign(Letters.Digits + Math.Abs(more), 11, 7.5f);
        for (int i = 0; i < choices; i++)
            if ((t.Class(cls, 18 + 2 * i) << 8 | t.Class(cls, 19 + 2 * i)) is > 0 and var troop)
            {
                s.Figure(figures.Icon(troop, Facing.Right), 1, 3 * i + 9);
                s.Write(texts.Class(troop), 4.5f, 3 * i + 10);
            }
        for (int i = 0; i < spells; i++)
            if (t.Class(cls, 24 + i) is not none and var spell)
                s.Write(spell < Spells.Count ? texts.Spell(spell) : texts.Monster(spell - Spells.Count), 21, 2 * i + 9);
    }
}
