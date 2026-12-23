using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Buying, selling and wearing things on the preparation screen. The rules are in <see cref="Trade"/>.</summary>
public partial class Shop(Battle battle, Texts texts, Windows windows, Action changed) : Control
{
    public Shop() : this(null!, null!, null!, null!) { }

    const int Rows = 10;        // things on one page of a list

    readonly PanelContainer _about = Skin.Panel(WindowColour.Dark);
    readonly TextureRect _picture = Skin.Picture(null!, new Vector2(96, 96));
    readonly Label _text = Skin.Label("");

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 20);
        row.AddChild(_picture);
        row.AddChild(_text);
        _about.AddChild(row);
        _about.CustomMinimumSize = new Vector2(760, 230);
        AddChild(_about);
        _about.Visible = false;
    }

    Vector2 Near => new(GetViewportRect().Size.X * .64f, 60);

    /// <summary>The original draws one picture for each pair of story treasures, except for the first (0x0603F61C).</summary>
    static Texture2D PictureOf(int item) =>
        Assets.Dots($"icons/{(item < 14 ? item - 1 : item < 18 ? item - 2 : item == 18 ? 16 : item - 2):D2}.png", 3);

    /// <summary>What a thing is and what it would do for everybody of the player's.</summary>
    void Show(int item)
    {
        _about.Visible = item > 0;
        if (item <= 0)
            return;
        _picture.Texture = PictureOf(item);
        var who = Heroes.Select(u => Trade.CanWear(battle, u, item) ? $"{texts.Name(u.Id)} {Change(u, item)}" : $"{texts.Name(u.Id)} 장비 불가");
        _text.Text = $"{texts.About(item)}\n{string.Join("   ", who)}";
        _about.ResetSize();
        _about.Position = new Vector2(60, GetViewportRect().Size.Y - _about.GetCombinedMinimumSize().Y - 30);
    }

    /// <summary>AT and DF now and with this thing instead of the one worn in its place.</summary>
    string Change(Unit u, int item)
    {
        var (at, df, _, _) = Combat.Values(battle, u[0], new Cell(u[0].X, u[0].Y));
        int old = item < Trade.FirstArmour ? u.Item1 : u.Item2;
        int Then(int kind) => battle.Tables.ItemEffect(item, kind) - battle.Tables.ItemEffect(old, kind);
        return $"AT {at}→{at + Then(0)} DF {df}→{df + Then(1)}";
    }

    List<Unit> Heroes => [.. battle.Units.Where(u => u.Side == 1 && SaveData.IsHero(u.Id) && u[0].Exists)];

    /// <summary>A list that may be longer than the window; the number chosen, or -1.</summary>
    async Task<int> Choose(string title, IReadOnlyList<Choice> lines, Func<int, int> itemOf, int start = 0)
    {
        int page = lines.Count > 0 ? Math.Min(start, lines.Count - 1) / Rows : 0;
        while (true)
        {
            int first = page * Rows, pages = (lines.Count + Rows - 1) / Rows;
            var shown = lines.Skip(first).Take(Rows).ToList();
            int here = shown.Count;
            if (pages > 1)
                shown.Add(new Choice($"다음 쪽 ({page + 1}/{pages})"));
            shown.Add(new Choice("끝"));
            int answer = await windows.Ask(title, shown, near: Near, start: Math.Clamp(start - first, 0, shown.Count - 1),
                moved: i => Show(i < here ? itemOf(first + i) : 0));
            Show(0);
            if (answer < 0 || answer == shown.Count - 1)
                return -1;
            if (answer < here)
                return first + answer;
            page = (page + 1) % pages;
            start = page * Rows;
        }
    }

    // ------------------------------------------------------------ the three windows

    public async Task Buy()
    {
        var goods = Trade.Goods(battle);
        int at = 0;
        while (true)
        {
            at = await Choose($"무엇을 사시겠습니까?   {battle.Save.Money * 10}P", [.. goods.Select(item => new Choice(texts.Item(item),
                battle.Save.Money >= Trade.ItemPrice(battle, item), $"{Trade.ItemPrice(battle, item) * 10}P", PictureOf(item)))], i => goods[i], at);
            if (at < 0)
                return;
            int thing = goods[at];
            if (!Heroes.Any(u => Trade.CanWear(battle, u, thing))
                && await windows.Ask("지금은 아무도 장비할 수 없습니다. 그래도 사시겠습니까?", "아니오", "예") != 1)
                continue;
            if (battle.Save.Bag.Find(0) < 0)
                await windows.Tell("더 가질 수 없습니다.");
            else if (Trade.Buy(battle, thing))
                await windows.Tell($"{Texts.Fill("[name][을/를] 샀습니다.", texts.Item(thing))}", picture: PictureOf(thing), seconds: .8);
            changed();
        }
    }

    public async Task Sell()
    {
        int at = 0;
        while (true)
        {
            var things = Enumerable.Range(0, Bag.Size).Where(p => Trade.CanSell(battle, p)).GroupBy(p => battle.Save.Bag[p].Item).OrderBy(g => g.Key)
                .Select(g => (Item: g.Key, Count: g.Count())).ToList();
            if (things.Count == 0)
            {
                await windows.Tell("팔 수 있는 아이템이 없습니다.");
                return;
            }
            at = await Choose($"무엇을 파시겠습니까?   {battle.Save.Money * 10}P", [.. things.Select(t =>
                new Choice(texts.Item(t.Item) + (t.Count > 1 ? $" x{t.Count}" : ""), true, $"+{Trade.Worth(battle, t.Item) * 10}P", PictureOf(t.Item)))],
                i => things[i].Item, at);
            if (at < 0)
                return;
            Trade.Sell(battle, things[at].Item);
            changed();
        }
    }

    public async Task Wear()
    {
        int who = 0;
        while (true)
        {
            var heroes = Heroes;
            if (heroes.Count > 1)
                who = await windows.Ask("누구의 장비를 바꾸시겠습니까?", [.. heroes.Select(u => new Choice(texts.Name(u.Id))), new Choice("끝")], near: Near, start: who);
            if (who < 0 || who >= heroes.Count)
                return;
            await Wear(heroes[who]);
            if (heroes.Count == 1)
                return;
        }
    }

    async Task Wear(Unit u)
    {
        string Now(int item) => item == 0 ? "없음" : texts.Item(item);
        int at = 0;
        while (true)
        {
            at = await windows.Ask($"{texts.Name(u.Id)}의 장비", [new($"무기: {Now(u.Item1)}"), new($"방어구와 장신구: {Now(u.Item2)}"), new("끝")], near: Near, start: at);
            if (at is not (0 or 1))
                return;
            bool weapon = at == 0;
            int worn = weapon ? u.Item1 : u.Item2;
            var things = Enumerable.Range(0, Bag.Size).Select(p => battle.Save.Bag[p])
                .Where(t => t.Item is > 0 and <= Trade.LastItem && t.Owner == Bag.Nobody && t.Item < Trade.FirstArmour == weapon)
                .Select(t => t.Item).Distinct().Order().ToList();
            if (things.Count == 0 && worn == 0)
            {
                await windows.Tell("장비할 것이 없습니다.");
                continue;
            }
            var lines = things.Select(t => new Choice(texts.Item(t), Trade.CanWear(battle, u, t), Picture: PictureOf(t))).ToList();
            if (worn != 0)
            {
                things.Add(0);
                lines.Add(new Choice("벗기"));
            }
            int chosen = await Choose($"지금: {Now(worn)}", lines, i => things[i]);
            if (chosen < 0)
                continue;
            Trade.Wear(battle, u, weapon, things[chosen]);
            changed();
        }
    }
}
