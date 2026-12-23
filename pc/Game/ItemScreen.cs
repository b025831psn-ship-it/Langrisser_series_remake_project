using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>0x0604110C: wearing, buying and selling things, on a wall of bricks. The rules are in <see cref="Trade"/>.</summary>
public partial class ItemScreen(Battle battle, IReadOnlyList<Unit> party, Figures figures, Texts texts) : SheetScreen
{
    public ItemScreen() : this(null!, [], null!, null!) { }

    const int PerPage = 5, ListTop = 13, FirstLine = 3, ListColumn = 1;
    const int TakeOff = 0, Leave = -1;                      // instead of a thing's number
    static readonly string[] Works = ["장비", "구입", "판매"];

    int _who;
    Sheet _everybody = null!, _one = null!;
    /// <summary>What everybody would wear if he took the thing under the pointer; null: as it is.</summary>
    int? _tried;
    bool _weapon;

    Unit Who => party[_who];

    public override void _Ready()
    {
        const int dots = 4;
        var bricks = new TextureRect
        {
            Texture = Assets.Dots("window/bricks.png", dots), StretchMode = TextureRect.StretchModeEnum.Tile, TextureFilter = TextureFilterEnum.Nearest,
        };
        AddChild(bricks);
        bricks.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        base._Ready();
        MouseFilter = MouseFilterEnum.Stop;
    }

    /// <summary>Returns when the player goes back.</summary>
    public async Task Run(int who)
    {
        _who = who;
        _everybody = Open(26, 1, 13, 26, DrawEverybody, solid: true);
        _one = Open(2, 4, 21, 10, DrawOne, solid: true);
        Open(1, 1, 14, 4, s => s.Middle("아이템 장비", 1), solid: true);
        await Movies.Fade(this, toBlack: false, speed: 1);
        while (true)
        {
            var owned = Owned(1, Trade.LastItem);
            var list = Open(ListColumn, ListTop, 25, 14, s => DrawList(s, texts.System(81), owned, prices: null), solid: true);
            var menu = Open(19, 1, 7, 8, s =>
            {
                for (int i = 0; i < Works.Length; i++)
                    s.Write(Works[i], 2, 1 + 2 * i);
            }, sounds: true, solid: true);
            int work = await menu.Choose(new(1, 1, Works.Length) { HasNext = party.Count > 1 });
            menu.QueueFree();
            list.QueueFree();
            if (work == Sheet.Next)
            {
                _who = (_who + 1) % party.Count;
                _one.Fresh();
                continue;
            }
            if (work == Sheet.Cancelled)
                break;
            var title = Open(15, 1, 8, 4, s => s.Middle(Works[work], 1), sounds: true, solid: true);
            await (work switch { 0 => Wear(), 1 => Buy(), _ => Sell() });
            title.QueueFree();
            Try(null);
        }
        await Movies.Fade(this, toBlack: true, speed: 1);
    }

    // ------------------------------------------------------------ the windows that stay

    void DrawEverybody(Sheet s)
    {
        for (int i = 0; i < party.Count; i++)
        {
            var u = party[i];
            int y = 3 * i + 1;
            bool able = _tried is not (> 0 and var thing) || Trade.CanWear(battle, u, thing);
            var (first, second) = (u.Item1, u.Item2);
            if (_tried is { } t and not Leave)
                (first, second) = _weapon ? (able ? t : 0, second) : (first, able ? t : 0);
            s.Figure(figures.Icon(u[0], Facing.Right), 1, y);
            s.Thing(first, 4, y + 1);
            s.Thing(second, 6, y + 1);
            s.Sign(1, 9, y + 1, Letters.Ink.Yellow);
            s.Number(u.At + Effect(first, second, 0), 11, y + 1);
            s.Sign(3, 9, y + 2, Letters.Ink.Yellow);
            s.Number(u.Df + Effect(first, second, 1), 11, y + 2);
            if (!able)
                s.Shade(10, y + 1, 2, 2);
        }
    }

    int Effect(int first, int second, int kind) => battle.Tables.ItemEffect(first, kind) + battle.Tables.ItemEffect(second, kind);

    /// <summary>0x0603F9B4.</summary>
    void DrawOne(Sheet s)
    {
        var u = Who;
        int With(int kind, int own) => own + battle.Tables.ItemEffect(u, kind);
        s.Figure(figures.Icon(u[0], Facing.Right), 1, 1);
        s.Middle(texts.Name(u.Id), 1, from: 3);
        s.Middle(texts.Class(u[0].Class), 3, from: 3);
        s.Shift(1);
        s.Signs(2, 5, Letters.Ink.Yellow, 1, 2);
        s.Number(With(0, u.At), 6, 5);
        s.Signs(9, 5, Letters.Ink.Green, 5, 6);
        s.Number(u.Mp, 13, 5);
        s.Sign(Letters.Slash, 14, 5);
        s.Number(u.MaxMp, 16, 5);
        s.Signs(2, 6, Letters.Ink.Yellow, 3, 4);
        s.Number(With(1, u.Df), 6, 6);
        s.Signs(9, 6, Letters.Ink.Green, 5, 7);
        s.Number(With(2, u.Move), 13, 6);
        s.Write("지휘 범위", 2, 7, Sheet.Small);
        s.Write("수정치", 9, 7, Sheet.Small);
        int range = With(3, u.CommandRange != 0 ? u.CommandRange + 1 : 0);
        s.Number(Math.Max(0, range - 1), 6, 8);
        s.Sign(1, 9, 8, Letters.Ink.Yellow);
        s.Sign(Letters.Plus, 10, 8);
        s.Number(With(4, u.ABonus), 12, 8);
        s.Sign(3, 14, 8, Letters.Ink.Yellow);
        s.Sign(Letters.Plus, 15, 8);
        s.Number(With(5, u.DBonus), 17, 8);
    }

    void Try(int? thing)
    {
        _tried = thing;
        _weapon = thing is > 0 and < Trade.FirstArmour || thing is null or <= 0 && _weapon;
        _everybody.Fresh();
    }

    // ------------------------------------------------------------ lists

    /// <summary>0x060405C4: what nobody wears and what this commander wears himself.</summary>
    List<int> Owned(int first, int last) =>
        [.. Enumerable.Range(0, Bag.Size).Select(p => battle.Save.Bag[p]).Where(t => t.Item >= first && t.Item <= last && (t.Owner == Bag.Nobody || t.Owner == Who.Id))
            .OrderBy(t => t.Owner != Who.Id).ThenBy(t => t.Item).Select(t => t.Item)];

    void DrawList(Sheet s, string title, IReadOnlyList<int> things, Func<int, int>? prices)
    {
        s.Write(title, 1, 1);
        if (prices != null)
        {
            s.Write(texts.System(78), 14, 1);
            s.Money(battle.Save.Money, 28, 1);
        }
        for (int i = 0; i < PerPage && s.First + i < things.Count; i++)
        {
            int thing = things[s.First + i], y = FirstLine + 2 * i;
            if (thing <= 0)
            {
                s.Write(texts.Item(thing == TakeOff ? 36 : 37), 2, y);
                continue;
            }
            s.Thing(thing, 2, y);
            s.Write(texts.Item(thing), 4, y, pale: !Trade.CanWear(battle, Who, thing));
            if (prices != null)
                s.Price(prices(thing), 28, y + 1);
        }
        s.Arrows(22);
    }

    Sheet.Lines Lines(IReadOnlyList<int> things) => new(1, FirstLine, things.Count, PerPage: PerPage)
    {
        Moved = i => Try(things[i]),
        Explain = i => things[i] > 0 ? Say(8, 8, sounds: true, solid: true, texts.About(things[i]).Split('\n')) : Task.CompletedTask,
    };

    /// <summary>0x060408D4: first a weapon, then another thing; taking back in the second leads to the first.</summary>
    async Task Wear()
    {
        int slot = 0;
        while (slot is 0 or 1)
        {
            _weapon = slot == 0;
            var things = _weapon ? Owned(1, Trade.FirstArmour - 1) : Owned(Trade.FirstArmour, Trade.LastItem);
            string kind = texts.System(67 + slot);
            if (things.Count == 0)
            {
                await Message(Texts.Fill(texts.System(77), kind));
                slot++;
                continue;
            }
            things.AddRange([Leave, TakeOff]);
            var list = Open(ListColumn, ListTop, 25, 14, s => DrawList(s, Texts.Fill(texts.System(66), kind), things, prices: null), sounds: true, solid: true);
            int at = 0;
            while (true)
            {
                at = await list.Choose(Lines(things), at);
                if (at < 0 || things[at] <= 0 || Trade.CanWear(battle, Who, things[at]))
                    break;
                Sounds.Effect(Sounds.Mistake);
            }
            list.QueueFree();
            Try(null);
            if (at < 0)
            {
                slot--;
                continue;
            }
            if (things[at] != Leave)
            {
                Trade.Wear(battle, Who, _weapon, things[at]);
                Sounds.Effect(things[at] == TakeOff ? Sounds.TakenOff : Sounds.PutOn);
                _one.Fresh();
                _everybody.Fresh();
            }
            slot++;
        }
    }

    /// <summary>0x06040C24.</summary>
    async Task Buy()
    {
        var goods = Trade.Goods(battle);
        var list = Open(ListColumn, ListTop, 30, 14, s => DrawList(s, texts.System(75), goods, thing => Trade.ItemPrice(battle, thing)), sounds: true, solid: true);
        int at = 0;
        while ((at = await list.Choose(Lines(goods), at)) >= 0)
        {
            int thing = goods[at];
            if (battle.Save.Bag.Find(0) < 0)
                await Message(texts.System(80));
            else if (Trade.CanWear(battle, Who, thing) || await Sure(Texts.Fill(texts.System(86), texts.Name(Who.Id)), texts.System(4)))
            {
                if (Trade.Buy(battle, thing))
                {
                    list.Fresh();
                    Sounds.Effect(Sounds.PutOn);
                    await Message(Texts.Fill(texts.System(84), texts.Item(thing)));
                }
                else
                    await Message(texts.System(79));
            }
        }
        list.QueueFree();
    }

    /// <summary>0x06040ED4.</summary>
    async Task Sell()
    {
        while (true)
        {
            List<int> things = [.. Enumerable.Range(0, Bag.Size).Where(p => Trade.CanSell(battle, p)).Select(p => battle.Save.Bag[p].Item)];
            if (things.Count == 0)
            {
                await Message(texts.System(83));
                return;
            }
            var list = Open(ListColumn, ListTop, 30, 14, s => DrawList(s, texts.System(76), things, thing => Trade.Worth(battle, thing)), sounds: true, solid: true);
            int at = await list.Choose(Lines(things));
            if (at >= 0 && Trade.Sell(battle, things[at]))
            {
                list.Fresh();
                Sounds.Effect(Sounds.PutOn);
                await Message(Texts.Fill(texts.System(85), texts.Item(things[at])));
            }
            list.QueueFree();
            if (at < 0)
                return;
        }
    }

    /// <summary>0x0603F27C: "no" is the first thing under the pointer.</summary>
    async Task<bool> Sure(params string[] lines)
    {
        var text = Open(3, 6, 34, 8, s =>
        {
            for (int i = 0; i < lines.Length; i++)
                s.Write(lines[i], 1, 1 + 2 * i);
        }, solid: true);
        var menu = Open(26, 11, 10, 6, s =>
        {
            float x = s.ColumnFor(texts.System(2), texts.System(3));
            s.Write(texts.System(2), x, 1);
            s.Write(texts.System(3), x, 3);
        }, sounds: true, solid: true);
        int answer = await menu.Choose(new(menu.ColumnFor(texts.System(2), texts.System(3)) - 1, 1, 2), start: 1);
        text.QueueFree();
        menu.QueueFree();
        return answer == 0;
    }
}
