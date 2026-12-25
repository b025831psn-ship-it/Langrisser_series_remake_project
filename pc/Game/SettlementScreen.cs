using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>0x0604AC8C: after a scenario the soldiers brought home are counted, then the enemies and the money for them.</summary>
public partial class SettlementScreen(Battle battle, Settlement settlement, Figures figures, Texts texts) : WholeScreen("13")
{
    public SettlementScreen() : this(null!, null!, null!, null!) { }

    const int AlliesTop = 4, EnemiesTop = 22, Left = 6;
    const int SavedForOneStep = 16, Counted = 21, Between = 31, Explosion = 19;

    /// <summary>What a line shows: soldiers alive, how many are counted so far and the lasting bonus.</summary>
    sealed class Row
    {
        public required Unit Unit;
        public int Soldiers, Saved, Steps;
    }

    sealed class Mark
    {
        public required int Column;
        public required double Since;
        public bool Heard;
    }

    readonly List<Row> _rows = [];
    readonly List<Mark> _marks = [];
    readonly Texture2D _ball = Assets.Texture("screen/ball.png"), _explosion = Assets.Texture("screen/explosion.png");
    Signs _signs = null!;
    Control _fallen = null!;
    Unit? _enemy;
    readonly HashSet<Member> _gone = [];
    int _money = settlement?.Money - settlement?.Prizes.Sum(p => p.Money) ?? 0;
    double _time;

    /// <summary>What is drawn dot by dot over the windows.</summary>
    partial class Signs(Action<Signs> draw) : Control
    {
        public Signs() : this(_ => { }) { }
        public override void _Draw() => draw(this);
        public override void _Process(double delta) => QueueRedraw();
    }

    public override void _Ready()
    {
        base._Ready();
        Window(Left, 1, 28, 4);
        Window(Left, EnemiesTop, 28, 5);
        Write(Page, "전과보고", Left + 2, 2.2f, LargeText);
        Write(Page, texts.System(78), Left + 13, 2.2f, LargeText);
        _fallen = new Control { MouseFilter = MouseFilterEnum.Ignore };
        Page.AddChild(_fallen);
        _signs = new Signs(DrawSigns) { MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Nearest };
        Page.AddChild(_signs);
    }

    public override void _Process(double delta) => _time += delta;

    /// <summary>Counts, waits for a button and grows dark.</summary>
    public async Task Run()
    {
        await Lighten(1);
        Sounds.Music(Sounds.MusicSettled);
        await Pictures(32);
        Brightness = .5f;                                   // 0x06015090: at once
        foreach (var troops in settlement.Saved)
            await Count(troops);
        foreach (var unit in battle.Units.Where(u => u[0].Exists && (u.Status & UnitStatus.Vampire) == 0 && (u.HomeSide & 12) != 0))
            await Reckon(unit);
        await AskForButton();
        Sounds.Effect(Sounds.Decide);
        await Darken(2);
    }

    /// <summary>0x0604A7DC.</summary>
    async Task Count(SavedTroops troops)
    {
        var hero = battle.Save.Hero(troops.Unit.Id);
        var row = new Row
        {
            Unit = troops.Unit, Soldiers = troops.Soldiers, Steps = hero.GuardSteps - troops.AGained,
            Saved = ((hero.SavedSoldiers - troops.Soldiers) % SavedForOneStep + SavedForOneStep) % SavedForOneStep,
        };
        _rows.Add(row);
        Write(Page, texts.Name(troops.Unit.Id), Left + 5.4f, AlliesTop + 2 * _rows.Count, SmallText);
        await Pictures(Counted);
        for (int i = 0; i < troops.Soldiers; i++)
        {
            bool full = ++row.Saved == SavedForOneStep;
            if (full)
                (row.Saved, row.Steps) = (0, hero.GuardSteps);
            Sounds.Effect(full ? Sounds.Counted : Sounds.Decide);
            await Pictures(Counted);
        }
        await Pictures(Between);
    }

    /// <summary>0x0604A640, 0x0604A540: an enemy with his soldiers; the fallen explode and bring money.</summary>
    async Task Reckon(Unit unit)
    {
        const int before = 11, last = 3, after = 21;
        _enemy = unit;
        _gone.Clear();
        _marks.Clear();
        Sounds.Effect(Sounds.Decide);
        await Pictures(Between);
        var prizes = settlement.Prizes.Where(p => p.Member.Unit == unit).ToList();
        foreach (var p in prizes)
        {
            _marks.Add(new Mark { Column = ColumnOf(p.Member), Since = _time + 2 / 60.0 });
            await Pictures(before);
            _money += p.Money;
            if (p.Member.IsCommander)
                await Pictures(last + after);          // until his explosion is over
        }
        await Pictures(last + after);
    }

    static int ColumnOf(Member m) => m.IsCommander ? 2 : 5 + 3 * m.Index;

    async Task AskForButton()
    {
        const int blink = 0x3C;
        var box = Window(10, EnemiesTop, 20, 4);
        box.AddChild(OrderWindows.Line("버튼을 누르십시오", 20, Tile));
        var reader = new Reader { AlsoCancel = true };
        AddChild(reader);
        for (double t = 0; !reader.Done.IsCompleted; t += GetProcessDeltaTime())
        {
            box.Visible = (int)(t * 60 / blink) % 2 == 0;
            await Pace.Frame(this);
        }
        reader.QueueFree();
        box.QueueFree();
    }

    void DrawSigns(Signs on)
    {
        void Sign(int tile, float column, float row, Letters.Ink ink = Letters.Ink.Green) =>
            Letters.Draw(on, tile, new Vector2(column, row) * Tile, Tile, ink);
        void Figure(Member m, float x, float y) =>
            on.DrawTextureRect(figures.Icon(m, Facing.Right), new Rect2(x * Dot, y * Dot, 24 * Dot, 24 * Dot), false);

        const int letterP = 9, smallP = 0x28, times = 0x38, digits = 0x80, lowerHalves = 0x10;
        const float height = 1.5f;          // level with the words
        string money = _money == 0 ? "0" : $"{_money}0";
        for (int i = 0; i < money.Length; i++)
        {
            int column = Left + 26 - money.Length + i, digit = digits + money[i] - '0';
            Sign(digit, column, height);
            Sign(digit + lowerHalves, column, height + 1);
        }
        Sign(letterP, Left + 26, height + 1, Letters.Ink.Yellow);

        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            int y = AlliesTop + 2 * i + 2;
            Sign(times, Left + 17, y);
            Sign(Letters.Digits + row.Soldiers, Left + 18, y);
            if (row.Saved >= 10)
                Sign(Letters.Digits + row.Saved / 10, Left + 21, y);
            Sign(Letters.Digits + row.Saved % 10, Left + 22, y);
            Sign(Letters.Slash, Left + 23, y);
            Sign(Letters.Plus, Left + 24, y);
            Sign(Letters.Digits + row.Steps, Left + 25, y);
            Sign(smallP, Left + 26, y);
            int x = (7 + i % 2) * Letters.Dots;
            Figure(row.Unit[0], x, 16 * i + 0x28);
            if (row.Unit[1].Exists)
                Figure(row.Unit[1], x + 0x60, 16 * i + 0x28);
        }
        if (_enemy == null)
            return;
        foreach (var m in _enemy.All.Take(Unit.Monster).Where(m => m.Exists && !_gone.Contains(m)))
            Figure(m, (Left + ColumnOf(m)) * Letters.Dots, (EnemiesTop + 1) * Letters.Dots);
        foreach (var mark in _marks)
            DrawMark(on, mark);
    }

    /// <summary>0x0604A2D8: a small ball, then five pictures of an explosion, two of the screen's pictures each.</summary>
    void DrawMark(Signs on, Mark mark)
    {
        const int gone = 3, pictures = 5;
        int step = (int)((_time - mark.Since) * 60 / 2);
        if (_time < mark.Since)
            return;
        if (!mark.Heard)
        {
            mark.Heard = true;
            Sounds.Effect(Explosion);
        }
        if (step >= gone)
            foreach (var m in _enemy!.All.Take(Unit.Monster).Where(m => ColumnOf(m) == mark.Column))
                _gone.Add(m);
        var corner = new Vector2((Left + mark.Column) * Letters.Dots, (EnemiesTop + 1) * Letters.Dots);
        if (step == 0)
            on.DrawTextureRect(_ball, new Rect2((corner + new Vector2(4, 4)) * Dot, _ball.GetSize() * Dot), false);
        else if (step <= pictures)
        {
            int side = _explosion.GetHeight();
            on.DrawTextureRectRegion(_explosion, new Rect2((corner - new Vector2(4, 4)) * Dot, side * Dot, side * Dot),
                new Rect2((step - 1) * side, 0, side, side));
        }
    }
}
