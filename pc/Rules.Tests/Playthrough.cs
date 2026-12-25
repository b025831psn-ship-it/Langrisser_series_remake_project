namespace Langrisser.Rules.Tests;

/// <summary>
/// Plays a scenario without real fights: units jump to random cells and fall in a random order. Only what the events do is
/// real. It shows how the rules are used and finds orders after which a scenario cannot be won.
/// </summary>
sealed class Playthrough
{
    const int Turns = 45, QuietTurns = 10;

    readonly Random _random;
    public Battle Battle { get; }
    public ScenarioEvents Events { get; }
    /// <summary>The first who must fall, as soon as he can be attacked; 0: nobody.</summary>
    public int First { get; init; }
    /// <summary>The player's units stay where they are before this turn.</summary>
    public int WalksFrom { get; init; } = 1;
    /// <summary>Percentage of the player's units that defeat somebody in a turn.</summary>
    public int Strength { get; init; } = 40;
    /// <summary>The movies that were shown, each with the turn: 1 is also the opening.</summary>
    public List<(int Number, int Turn)> Movies { get; } = [];
    /// <summary>Sees everything the rules want to show, from the opening on.</summary>
    readonly Action<Show>? _watch;
    /// <summary>For so many turns there has been no enemy on the map.</summary>
    int _quiet;

    public Playthrough(int scenario, int seed, Fixes fixes, SaveData? carried = null, GameFiles? files = null, Action<Show>? watch = null)
    {
        (_random, _watch) = (new Random(seed), watch);
        files ??= GameData.Second;
        var file = files.Scenario(scenario);
        var save = carried ?? ScenarioStart.NewGame(files.Tables);
        Battle = ScenarioStart.Create(files.Tables, save, file, new Rng(seed), fixes);
        Events = new ScenarioEvents(Battle, file);
        for (int i = 0; i < file.StartCells.Count; i++)
            ScenarioStart.Deploy(Battle, Battle.Units[i], file.StartCells[i]);
        ScenarioStart.Begin(Events).Run(Answer);
    }

    /// <summary>True when the player did everything he could and the scenario still goes on.</summary>
    public bool CannotBeWon { get; private set; }

    public void Play()
    {
        for (int turn = 1; turn <= Turns && Goes; turn++)
        {
            Battle.Save.Turn = turn;
            Phase(Rules.Phase.Player, OurUnits, Enemies, Strength);
            Phase(Rules.Phase.Enemy, Enemies, Friends, chance: 15);
            _quiet = Enemies.Any() ? 0 : _quiet + 1;
        }
        CannotBeWon = Goes && _quiet >= QuietTurns;
    }

    bool Goes => Events.Outcome.Kind == EndKind.GoesOn;
    IEnumerable<Unit> OurUnits => Battle.Units.Where(u => u.OnMap && u.Side == 1);
    IEnumerable<Unit> Enemies => Battle.Units.Where(u => u.OnMap && (u.Side & 12) != 0);
    /// <summary>Those who may fall without a defeat in most scenarios.</summary>
    IEnumerable<Unit> Friends => Battle.Units.Where(u => u.OnMap && u.Side == 3);

    void Phase(Phase phase, IEnumerable<Unit> side, IEnumerable<Unit> others, int chance)
    {
        Events.PhaseStarts(phase).Run(Answer);
        foreach (var unit in side.ToList())
        {
            if (!Goes || !unit.OnMap)
                continue;
            Growth.LevelUps(Battle).Run(Answer);
            Events.UnitActs(unit).Run(Answer);
            if (!Goes || !unit.OnMap)
                continue;
            if (phase == Rules.Phase.Player && Battle.Save.Turn >= WalksFrom)
                Jump(unit[0]);
            var targets = others.Where(u => !u.AlliedWith(unit)).ToList();
            var first = targets.Find(u => u.Id == First);
            if (first != null || targets.Count > 0 && _random.Next(100) < chance)
                Fight(unit[0], (first ?? targets[_random.Next(targets.Count)])[0], phase == Rules.Phase.Player);
            else if (Goes)
                Events.AfterMove().Run(Answer);
        }
    }

    void Jump(Member m)
    {
        var cell = new Cell(_random.Next(1, Battle.Ground.Width - 1), _random.Next(1, Battle.Ground.Height - 1));
        if (Battle.At(cell) == null)
            (m.X, m.Y) = (cell.X, cell.Y);
    }

    void Fight(Member attacker, Member defender, bool byPlayer)
    {
        Events.BeforeFight(attacker, defender).Run(Answer);
        if (!Goes || !attacker.Unit.OnMap || !defender.Unit.OnMap)
            return;
        defender.Hp = 0;
        Aftermath.AfterFight(Battle, attacker, defender);
        Events.AfterFight(attacker, defender, byPlayer).Run(Answer);
        if (Goes)
            Aftermath.ClearFallen(Battle).Run(Answer);
    }

    void Answer(Show show)
    {
        _watch?.Invoke(show);
        if (show is Movie movie)
            Movies.Add((movie.Number, Battle.Save.Turn));
        else if (show is EventFight fight)
            fight.HpAfter = (fight.Attacker.Hp, _random.Next(fight.Defender.Hp + 1));
        else if (show is Question { Answered: false } q)
            q.Answer = _random.Next(q switch { AskOfThree => 3, AskClass c => c.Classes.Count, AskDiscard d => d.Rows.Count, _ => 2 });
    }
}
