using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Before a scenario: its story, and hiring soldiers, buying things and putting them on.</summary>
public partial class Preparation(Battle battle, ScenarioFile file, Figures figures, Texts texts) : Control
{
    public Preparation() : this(null!, null!, null!, null!) { }

    readonly Windows _windows = new();
    readonly VBoxContainer _party = new();
    readonly Label _money = Skin.Label("", Skin.Green);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var bricks = new TextureRect
        {
            Texture = Assets.Dots("window/bricks.png", 4), StretchMode = TextureRect.StretchModeEnum.Tile, Modulate = new Color(.55f, .55f, .6f),
        };
        AddChild(bricks);
        bricks.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_windows);
    }

    /// <summary>False: back to the title.</summary>
    public async Task<bool> Run()
    {
        await Story();
        if (Windows.Automatic != null)
            foreach (var u in Heroes)
            {
                while (Trade.Hire(battle, u, Trade.Hirable(battle, u)[0])) { }
                Deploy(u);
            }
        var box = Skin.Panel(WindowColour.Dark);
        AddChild(box);
        MoveChild(_windows, -1);
        box.Position = new Vector2(60, 60);
        box.Size = new Vector2(GetViewportRect().Size.X * .56f, 0);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 14);
        box.AddChild(rows);
        var head = new HBoxContainer();
        head.AddChild(Skin.Label($"시나리오 {battle.Tables.Chapter(battle.Save.Scenario)} 「{texts.Title(battle.Save.Scenario)}」 출격 준비", Skin.Yellow));
        _money.HorizontalAlignment = HorizontalAlignment.Right;
        _money.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(_money);
        rows.AddChild(head);
        rows.AddChild(_party);
        _party.AddThemeConstantOverride("separation", 18);

        var shop = new Shop(battle, texts, _windows, ShowParty);
        AddChild(shop);
        MoveChild(_windows, -1);
        int at = 0;
        while (true)
        {
            ShowParty();
            var heroes = Heroes;
            var lines = new List<Choice> { new("출격") };
            lines.AddRange(heroes.Select(u => new Choice($"{texts.Name(u.Id)}의 용병")));
            lines.AddRange([new("장비"), new("물건 사기"), new("물건 팔기"), new("승리 조건"), new("이야기 다시 보기"), new("제목으로")]);
            at = await _windows.Ask("무엇을 하시겠습니까?", lines, mayCancel: false, near: new Vector2(GetViewportRect().Size.X * .64f, 60), start: at);
            if (at == 0)
            {
                bool hired = heroes.Any(u => Trade.Hired(u) > 0);
                if (hired || Pace.Automatic || await _windows.Ask("용병을 한 명도 고용하지 않았습니다. 그대로 출격할까요?", "출격", "돌아가기") == 0)
                {
                    await Close();
                    return true;
                }
            }
            else if (at <= heroes.Count)
                await Hire(heroes[at - 1]);
            else if (at == heroes.Count + 1)
                await shop.Wear();
            else if (at == heroes.Count + 2)
                await shop.Buy();
            else if (at == heroes.Count + 3)
                await shop.Sell();
            else if (at == heroes.Count + 4)
                await _windows.Tell(PlayerTurn.Objectives(texts), WindowColour.Dark, seconds: 0);
            else if (at == heroes.Count + 5)
                await Story();
            else if (await _windows.Ask("제목으로 돌아가시겠습니까?\n고용한 용병과 산 물건은 남지 않습니다.", "제목으로", "계속하기") == 0)
                return false;
        }
    }

    List<Unit> Heroes => [.. battle.Units.Where(u => u.Side == 1 && SaveData.IsHero(u.Id) && u[0].Exists)];

    /// <summary>The screen goes dark, and its music ends with it.</summary>
    async Task Close()
    {
        Sounds.EndMusic();
        await Movies.Fade(this, toBlack: true);
        while (Sounds.MusicSounds && !Pace.Skipping && !Pace.Automatic)
            await Pace.Frame(this);
    }

    async Task Story()
    {
        Sounds.Music(Sounds.MusicStory);
        string number = battle.Tables.Chapter(battle.Save.Scenario).ToString();
        foreach (var page in texts.Pages("briefing", 1, number))
            await _windows.Tell(page.Replace('　', ' '), WindowColour.Dark, seconds: 0);
        await Close();
        Sounds.Music(Sounds.MusicPreparation);
        GetChild(-1).QueueFree();
        await Movies.Fade(this, toBlack: false);
    }

    void ShowParty()
    {
        _money.Text = $"소지금 {battle.Save.Money * 10}P";
        foreach (var child in _party.GetChildren())
            child.QueueFree();
        foreach (var u in Heroes)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 18);
            row.AddChild(Skin.Picture(figures.Icon(u[0]), new Vector2(144, 144)));
            var lines = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddChild(lines);
            lines.AddChild(Skin.Label($"{texts.Name(u.Id)}  {texts.Class(u[0].Class)}  레벨 {u.Level}", Skin.Yellow));
            var (a, d) = Combat.Bonus(battle, u);
            lines.AddChild(Skin.Label($"AT {u.At + battle.Tables.ItemEffect(u, 0)}  DF {u.Df + battle.Tables.ItemEffect(u, 1)}  MP {u.Mp}/{u.MaxMp}  이동 {u.Move}\n장비 {Worn(u)}\n지휘 범위 {u.CommandRange}  수정 A+{a} D+{d}"));
            var men = new HBoxContainer();
            for (int k = 1; k <= Trade.HireLimit(battle, u); k++)
                men.AddChild(u[k].Exists ? Skin.Picture(figures.Icon(u[k]), new Vector2(96, 96)) : Empty());
            lines.AddChild(men);
            _party.AddChild(row);
        }
    }

    string Worn(Unit u) => string.Join(", ", new[] { u.Item1, u.Item2 }.Where(i => i != 0).Select(texts.Item).DefaultIfEmpty("없음"));

    static Control Empty()
    {
        var place = new Panel { CustomMinimumSize = new Vector2(96, 96) };
        place.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(1, 1, 1, .05f), BorderColor = new Color(1, 1, 1, .25f), BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2,
            BorderWidthBottom = 2,
        });
        return place;
    }

    /// <summary>One line for every kind of soldier; choosing it again hires another one.</summary>
    async Task Hire(Unit u)
    {
        int at = 0;
        while (true)
        {
            var kinds = Trade.Hirable(battle, u);
            int hired = Trade.Hired(u), limit = Trade.HireLimit(battle, u);
            var lines = kinds.Select(c =>
            {
                int price = Trade.Price(battle, c);
                var t = battle.Tables;
                return new Choice($"{texts.Class(c)} 고용  (AT {t.ClassAt(c)} DF {t.ClassDf(c)} 이동 {t.ClassMove(c)})",
                    hired < limit && battle.Save.Money >= price, $"{price * 10}P");
            }).ToList();
            lines.Add(new Choice("한 명 해고", hired > 0, hired > 0 ? $"+{Trade.Price(battle, u[hired].Class) * 10}P" : ""));
            lines.Add(new Choice("끝"));
            at = await _windows.Ask($"{texts.Name(u.Id)}의 용병 {hired}/{limit}", lines, near: new Vector2(GetViewportRect().Size.X * .42f, 420), start: at);
            if (at < 0 || at == lines.Count - 1)
                return;
            if (at == kinds.Count)
                Trade.Dismiss(battle, u);
            else
                Trade.Hire(battle, u, kinds[at]);
            Deploy(u);
            ShowParty();
        }
    }

    void Deploy(Unit u)
    {
        int place = file.Party.ToList().IndexOf(u.Id);
        if (place >= 0)
            ScenarioStart.Deploy(battle, u, file.StartCells[place]);
    }
}
