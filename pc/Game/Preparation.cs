using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>0x0603AD94: before a scenario, over its map: hiring soldiers, things to wear, a look at the map, and off.</summary>
public partial class Preparation(Theatre stage, ScenarioFile file, Func<Task<Act>> input, Director director, Func<SavedGame> now) : SheetScreen
{
    public Preparation() : this(null!, null!, null!, null!, null!) { }

    const int Wide = 18, Swing = 17, FarLeft = 2, FarRight = 19, Hiring = 0, Things = 1, Placing = 2, Off = 3;
    static readonly string[] Works = ["병사 배속", "아이템 장비", "지휘관 배치", "출격"];

    Battle Battle => stage.Scene.Battle;
    Texts Texts => stage.Texts;
    List<Unit> _party = [];
    Sheet? _money, _names, _works, _about;
    int _at;

    /// <summary>False: back to the title.</summary>
    public async Task<bool> Run()
    {
        // 0x0603A47C: a hero may stand nowhere yet if the player is to place them
        _party = [.. Battle.Units.Where(u => u.Side == 1 && u[0].Exists && !u.Status.HasFlag(UnitStatus.OffMap))];   // not those who join later
        if (!file.CellsAreFixed)
            _party.ForEach(u => ScenarioStart.TakeAway(Battle, u));
        if (Windows.Automatic != null)
        {
            foreach (var (u, cell) in _party.Select(u => (u, file.StartCells[file.Party.ToList().IndexOf(u.Id)])).Where(p => _cells.Contains(p.Item2)))
            {
                if (Trade.Hirable(Battle, u) is [var troops, ..])           // some have nobody to hire
                    while (Trade.Hire(Battle, u, troops)) { }
                ScenarioStart.PlaceAt(Battle, u, cell);
                Deploy(u);
            }
            return true;
        }
        stage.Scene.PlacingOn = file.CellsAreFixed ? [] : _cells;
        Bag.ReturnFromAbsent(Battle.Save, [.. _party.Select(u => u.Id)]);
        stage.Scene.MenuOpen = true;
        stage.View().Focus(new Vector2(file.StartCells[0].X + .5f, file.StartCells[0].Y + .5f));
        ShowFlags();
        stage.Hud.ShowTurn(always: true);
        Sounds.Music(Sounds.MusicPreparation);
        stage.Hud.Point(file.StartCells[0]);
        MainWindows();
        await Lighten();
        int work = Hiring;
        while (true)
        {
            work = await _works!.Choose(new(_works.ColumnFor(Works) - 1, 1, Works.Length), Math.Max(work, 0));
            if (work == Sheet.Cancelled)
            {
                // the original has no way back from here
                if (await Sure(Texts, false, "타이틀로 돌아가시겠습니까?", "고용과 구입은 없던 일이 됩니다."))
                {
                    await Leave();
                    return false;
                }
                continue;
            }
            if (work == Off && Unready() is { } why)
            {
                await Message(why, solid: false);
                continue;
            }
            if (work == Off)
            {
                Shut();
                var question = new SaveQuestion(Texts, now);
                stage.Windows.AddChild(question);
                await question.Save();
                question.QueueFree();
                await Leave();
                stage.Scene.PlacingOn = [];
                return true;
            }
            await SwingOver(work);
            bool again = true;
            while (again && await _names!.Choose(Names, _at) is >= 0 and var chosen)
            {
                _at = chosen;
                again = work switch { Hiring => await Hire(_party[chosen]), Things => await Wear(), _ => await Place(_party[chosen]) };
            }
            if (_about != null)
                await SwingBack();
            else if (_works == null)
                MainWindows();
        }
    }

    Sheet.Lines Names => new(NameColumn(_names!) - 1, 3, _party.Count) { Moved = i => { _at = i; _about?.Fresh(); } };

    Task Lighten() => Fade(false, 2);

    async Task Fade(bool on, int speed)
    {
        stage.Curtain.Visible = true;
        await Pace.Over(this, 8 * speed * Pace.Picture, t => stage.Curtain.Color = Colors.Black with { A = on ? t : 1 - t });
        stage.Curtain.Visible = on;
    }

    /// <summary>The screen goes dark, and its music ends with it.</summary>
    async Task Leave()
    {
        Sounds.EndMusic();
        await Fade(true, 2);
        while (Sounds.MusicSounds && !Pace.Skipping)
            await Pace.Frame(this);
        stage.Scene.MenuOpen = false;
        stage.Hud.ShowTurn();
    }

    /// <summary>
    /// What still has to be done, or null. In Langrisser I (0x06039020) there may be more commanders than cells: every cell is
    /// taken, Ledin stands on one of them, and whoever stays behind has no soldiers.
    /// </summary>
    string? Unready()
    {
        const int notAll = 87, notLedin = 90, soldiersLeft = 91;
        if (!Battle.Tables.IsFirst)
            return _party.All(ScenarioStart.IsPlaced) ? null : Texts.System(notAll);
        if (file.CellsAreFixed)
            return null;
        if (_party.Count(ScenarioStart.IsPlaced) < Math.Min(_cells.Count, _party.Count))
            return Texts.System(notAll);
        if (!ScenarioStart.IsPlaced(_party[0]))
            return Texts.System(notLedin);
        return _party.Find(u => !ScenarioStart.IsPlaced(u) && u[1].Exists) is { } behind ? Texts.Fill(Texts.System(soldiersLeft), Texts.Name(behind.Id)) : null;
    }

    /// <summary>The file has a place for everybody; those that are none lie outside the map.</summary>
    readonly List<Cell> _cells = [.. (file?.StartCells ?? []).Where(c => c.X != 255)];

    // ------------------------------------------------------------ the windows

    void Shut()
    {
        foreach (var sheet in new[] { _money, _names, _works, _about })
            sheet?.QueueFree();
        (_money, _names, _works, _about) = (null, null, null, null);
    }

    Sheet Purse(int column) => Open(column, 2, Wide, 4, s =>
    {
        s.Write(Texts.System(78), Sheet.Margin, 1);
        s.Money(Battle.Save.Money, 15, 1);
    });

    Sheet People(int column, string title) => Open(column, 2, Wide, 2 * _party.Count + 4, s =>
    {
        s.Line(title, 1, left: true);
        for (int i = 0; i < _party.Count; i++)
            s.Write(Texts.Name(_party[i].Id), NameColumn(s), 3 + 2 * i, pale: ScenarioStart.IsPlaced(_party[i]));
    });

    /// <summary>Where the commanders' names begin in their window.</summary>
    float NameColumn(Sheet s) => s.ColumnFor(_party.Select(u => Texts.Name(u.Id)));

    void MainWindows()
    {
        Shut();
        _names = People(FarRight, "지휘관");
        _money = Purse(FarLeft);
        _works = Open(FarLeft, 6, Wide, 10, s =>
        {
            for (int i = 0; i < Works.Length; i++)
                s.Write(Works[i], s.ColumnFor(Works), 1 + 2 * i);
        });
    }

    /// <summary>
    /// The windows change sides, a tile with every picture (timed in the running original: 17 tiles in 17 pictures; its
    /// wait of 2 is one picture). `move` gets the way they have gone.
    /// </summary>
    async Task GoAcross(Action<float> move)
    {
        await Pictures(3);
        await Pace.Over(this, Swing * Pace.Picture, t => move(t * Swing));
    }

    async Task SwingOver(int work)
    {
        await GoAcross(way =>
        {
            _names!.Column = FarRight - way;
            _money!.Column = _works!.Column = FarLeft + way;
        });
        Shut();
        _money = Purse(FarRight);
        _about = Open(FarRight, 6, Wide, 13, DrawCommander);
        _names = People(FarLeft, Works[work]);
    }

    async Task SwingBack()
    {
        await GoAcross(way =>
        {
            _names!.Column = FarLeft + way;
            _money!.Column = _about!.Column = FarRight - way;
        });
        MainWindows();
    }

    /// <summary>The values stand so much lower than in the original, clear of the Korean letters above them.</summary>
    const float Under = .35f;

    /// <summary>0x0603A718.</summary>
    void DrawCommander(Sheet s)
    {
        var u = _party[_at];
        var t = Battle.Tables;
        s.Line(Texts.Name(u.Id), 1, left: true);
        s.Line(Texts.Class(u[0].Class), 3, left: true);
        s.Shift(.8f);
        s.Signs(1, 5 + Under, Letters.Ink.Green, 10, 7);
        s.Number(u.Level, 4, 5 + Under);
        s.Gauge(u, t.ExpNeeded(u[0].Class), 5, 5 + Under);
        s.Signs(1, 6 + Under, Letters.Ink.Yellow, 1, 2);
        s.Number(t.WithItems(u, 0, u.At), 4, 6 + Under);
        s.Signs(6, 6 + Under, Letters.Ink.Yellow, 3, 4);
        s.Number(t.WithItems(u, 1, u.Df), 9, 6 + Under);
        s.Signs(1, 7 + Under, Letters.Ink.Green, 5, 6);
        s.Number(u.Mp, 4, 7 + Under);
        s.Thing(u.Item1, 10, 6 + Under);
        s.Thing(u.Item2, 12, 6 + Under);
        int hired = Trade.Hired(u);
        if (hired == 0)
            return;
        int troop = u[1].Class;
        s.Write(Texts.Class(troop), 1, 9 - Clear, Sheet.Small);
        s.Sign(Times, 9, 9);
        s.Sign(Letters.FigureHp + hired, 10, 9);
        s.Sign(Letters.Slash, 11, 9);
        s.Number(Trade.HireLimit(Battle, u), 12, 9);
        s.Price(Trade.Price(Battle, troop), 12, 10, hire: true);
        Values(s, troop, u, 11);
    }

    const int Times = 0x38;
    /// <summary>A small name stands so much higher than in the original, clear of the values below it.</summary>
    const float Clear = .25f;

    /// <summary>A20+04 D14+02: a soldier's own values and what his commander adds.</summary>
    void Values(Sheet s, int troop, Unit u, int y)
    {
        s.Sign(1, 1, y, Letters.Ink.Yellow);
        s.Number(Battle.Tables.ClassAt(troop), 3, y);
        s.Sign(Letters.Plus, 4, y);
        s.Number(u.ABonus, 6, y, zeros: true);
        s.Sign(3, 8, y, Letters.Ink.Yellow);
        s.Number(Battle.Tables.ClassDf(troop), 10, y);
        s.Sign(Letters.Plus, 11, y);
        s.Number(u.DBonus, 13, y, zeros: true);
    }

    // ------------------------------------------------------------ hiring

    /// <summary>0x0603BB54. True to go on with the list of commanders; the windows are closed if there is something to see.</summary>
    async Task<bool> Hire(Unit u)
    {
        const int perPage = 3;
        var kinds = Trade.Hirable(Battle, u);
        int before = Trade.Hired(u), at = Math.Max(0, before > 0 ? kinds.IndexOf(u[1].Class) : 0);
        bool straight = before > 0;
        while (true)
        {
            var list = Open(6, 9, 26, 11, s => DrawKinds(s, kinds), sounds: true);
            var lines = new Sheet.Lines(1, 2, kinds.Count, perPage, perPage);
            list.Show(lines, at);
            if (!straight)
            {
                do
                {
                    int chosen = await list.Choose(lines, at);
                    if (chosen < 0)
                    {
                        list.QueueFree();
                        return Trade.Hired(u) == before || await ShowHired(u);
                    }
                    at = chosen;
                }
                while (!Trade.Hire(Battle, u, kinds[at]));
                Changed(u);
            }
            straight = false;
            var one = Open(8, 13, 17, 10, s => DrawHired(s, u, kinds[at]), sounds: true);
            int line = 0;
            while (Trade.Hired(u) > 0)
            {
                int answer = await one.Choose(new(1.8f, 5, 2), line);
                if (answer == 1)
                {
                    one.QueueFree();
                    list.QueueFree();
                    if (Trade.Hired(u) > before)
                        return await ShowHired(u);
                    Shut();
                    return false;
                }
                line = one.At;
                if (answer == 0)
                {
                    if (Trade.Hired(u) == Trade.HireLimit(Battle, u))
                        line = 1;
                    else
                        Trade.Hire(Battle, u, kinds[at]);
                }
                else if (line == 0)
                    Trade.Dismiss(Battle, u);
                Changed(u);
                one.Fresh();
            }
            one.QueueFree();
            list.QueueFree();
            await Pictures(7);
        }
    }

    void Changed(Unit u)
    {
        Deploy(u);
        _money!.Fresh();
        _about!.Fresh();
    }

    /// <summary>Letters for the kinds of troops, the longest of which has three syllables.</summary>
    const int Kind = 48;

    void DrawKinds(Sheet s, IReadOnlyList<int> kinds)
    {
        var t = Battle.Tables;
        for (int i = 0; i < 3 && s.First + i < kinds.Count; i++)
        {
            int troop = kinds[s.First + i], y = 3 * i + 1;
            s.Figure(stage.Scene.Figures.Icon(troop, Facing.Right), 2, y);
            s.Write(Texts.Class(troop), 5, y + 1 - Clear, Sheet.Small);
            s.Price(Trade.Price(Battle, troop), 18, y + 1 - Clear, hire: true);
            s.Write(Texts.Troop(t.TroopType(troop)), 19.5f, y + 1, Kind);          // clear of the page's arrows
            s.Signs(5, y + 2, Letters.Ink.Yellow, 1, 2);
            s.Number(t.ClassAt(troop), 8, y + 2);
            s.Signs(10, y + 2, Letters.Ink.Yellow, 3, 4);
            s.Number(t.ClassDf(troop), 13, y + 2);
            s.Signs(15, y + 2, Letters.Ink.Green, 5, 7);
            s.Number(t.ClassMove(troop), 18, y + 2);
        }
        s.Arrows(24);
    }

    /// <summary>0x0603B6D4.</summary>
    void DrawHired(Sheet s, Unit u, int troop)
    {
        s.Shift(.8f);
        s.Write(Texts.Class(troop), 1, 2 - Clear, Sheet.Small);
        s.Price(Trade.Price(Battle, troop), 13, 2 - Clear, hire: true);
        Values(s, troop, u, 3);
        s.Figure(stage.Scene.Figures.Icon(troop, Facing.Right), 3, 4);
        int hired = Trade.Hired(u);
        s.Sign(Times, 7, 6);
        s.Sign(0x80 + hired, 8, 5);
        s.Sign(0x90 + hired, 8, 6);
        s.Sign(Letters.Slash, 9, 6);
        s.Number(Trade.HireLimit(Battle, u), 10, 6);
        const float kind = 11.3f, room = 17 - 1 - .8f - kind;
        string type = Texts.Troop(Battle.Tables.TroopType(troop));
        int size = Skin.Fitting(type, room * s.Side, Sheet.Large);
        s.Write(type, kind, size == Sheet.Large ? 5.3f : 5.6f, size == Sheet.Large ? 0 : size);
        s.Write("결정", 2.4f, 7);
    }

    /// <summary>
    /// 0x06041C88: the windows close and the cursor goes to the commander with his new soldiers. Without a cell there is
    /// nothing to see, and the first menu comes back.
    /// </summary>
    async Task<bool> ShowHired(Unit u)
    {
        if (!ScenarioStart.IsPlaced(u))
            return false;
        Shut();
        stage.Scene.MenuOpen = false;
        await director.CursorTo(new Cell(u[0].X, u[0].Y));
        await Pictures(6);
        stage.Scene.MenuOpen = true;
        return false;
    }

    void Deploy(Unit u)
    {
        if (ScenarioStart.IsPlaced(u))
            ScenarioStart.Deploy(Battle, u, new Cell(u[0].X, u[0].Y));
        ShowFlags();
    }

    void ShowFlags() => stage.Scene.Flags = file.CellsAreFixed ? [] : [.. _cells.Where(c => Battle.At(c) is not { } m || stage.Scene.PoseOf(m).Hidden)];

    // ------------------------------------------------------------ things and the map

    async Task<bool> Wear()
    {
        Shut();
        await Fade(true, 1);
        var screen = new ItemScreen(Battle, _party, stage.Scene.Figures, Texts);
        GetParent().AddChild(screen);
        stage.Curtain.Visible = false;
        await screen.Run(_at);
        stage.Curtain.Color = Colors.Black;
        screen.QueueFree();
        MainWindows();
        await Fade(false, 1);
        return false;
    }

    int _nextCell;

    /// <summary>0x06041A08: the player gives the commander one of the start cells; where they are fixed he only looks at the map.</summary>
    async Task<bool> Place(Unit chosen)
    {
        Shut();
        if (file.CellsAreFixed)
            await Say(9, 6, sounds: true, solid: false, Texts.System(73), Texts.System(89));
        stage.Scene.MenuOpen = false;
        stage.Scene.Cursor ??= file.StartCells[0];
        while (true)
        {
            var act = await input();
            if (act is Act.Next)
            {
                _nextCell = (_nextCell + 1) % _cells.Count;
                await director.CursorTo(_cells[_nextCell]);
                continue;
            }
            if (act is Act.Pick(var c) && !_cells.Contains(c))
            {
                await Pictures(6);
                if (Battle.At(c) is { } m)
                    await Describe(m);
                else
                    Sounds.Effect(Sounds.Mistake);
                continue;
            }
            if (act is not (Act.Cancel or Act.Pick))
                continue;
            if (act is Act.Pick(var cell) && !file.CellsAreFixed)
                await Stand(chosen, cell);
            Sounds.Effect(Sounds.Decide);
            if (act is Act.Cancel && stage.Scene.Cursor is { } at && Battle.At(at) is { } hero && _party.IndexOf(hero.Unit) is >= 0 and var who)
                _at = who;
            stage.Scene.MenuOpen = true;
            return false;
        }
    }

    /// <summary>0x06041800: the commander and one soldier after the other appear; whoever stood there is already elsewhere.</summary>
    async Task Stand(Unit u, Cell cell)
    {
        if (!ScenarioStart.PlaceAt(Battle, u, cell))
            return;
        foreach (var m in u.All)
            stage.Scene.Poses[m] = new Pose { Hidden = true };
        ShowFlags();
        await director.CursorTo(cell);
        foreach (var m in u.All)
        {
            stage.Scene.Poses.Remove(m);
            if (m.IsCommander)
                ShowFlags();
            if (m.Alive)
                await Pictures(m.IsCommander ? 8 : 5);
        }
    }

    async Task Describe(Member m)
    {
        Sounds.Effect(Sounds.Decide);
        stage.Scene.MenuOpen = true;
        var about = m.IsCommander ? new CommanderWindow(Battle, m.Unit, Texts) : null;
        if (about != null)
            stage.Windows.Layer.AddChild(about);
        await PlayerTurn.Describe(stage, m, own: m.Unit.Side == 1);
        about?.QueueFree();
        stage.Scene.MenuOpen = false;
    }
}
