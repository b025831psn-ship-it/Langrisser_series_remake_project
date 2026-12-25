using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Gives the player's orders for checks. It wants to win, but also to see much: like the players of the comparison with the
/// original (GameRecord in the tests) everybody has an aim, and those who explore first go where the events lie in wait.
/// </summary>
public sealed class Pilot(TurnFlow flow, Random random, bool explores)
{
    public const int Hostile = 12;
    const int Friendly = 3, LastTurnOfExploring = 14;

    readonly Battle _battle = flow.Battle;

    /// <summary>Every enemy falls at the first blow and nobody of the own side stays hurt: for scenarios with little time.</summary>
    public bool Overwhelms { get; init; }
    /// <summary>The enemy who must not fall (his number), or 0. Nobody casts spells then, for they hit whoever stands there.</summary>
    public int Spares { get; init; }

    readonly Dictionary<Unit, Cell?> _places = [];
    readonly HashSet<int> _visited = [];

    /// <summary>What heroes may bring from the scenarios before: classes, values, spells, things, money and what was decided.</summary>
    public static void LivedThrough(SaveData save, Random random, int seed)
    {
        const int classRows = 0x0607527C, noClass = 0xFF, lastItem = 35, storyFlags = 80, things = 6;
        var t = Assets.Tables();
        int chapter = Math.Clamp(t.Chapter(save.Scenario), 1, t.Edition.LastChapter);
        save.Money = 200 * chapter;
        var story = save.Story;
        for (int f = 0; f < storyFlags; f++)
            story[f] = random.Next(100) < seed % 3 * 35;
        for (int i = 0; i < Math.Min(chapter, things); i++)
            save.Bag[i] = (random.Next(1, lastItem + 1), Bag.Nobody);
        for (int id = 1; id <= t.Edition.HeroCount; id++)
        {
            var h = save.Hero(id);
            for (int step = chapter / 5; step > 0; step--)
            {
                int row = t.Pointer(t.At(classRows) + 4 * id);
                while (t.U8(row) != noClass && t.U8(row) != (h.Class & 0xFF))
                    row += 3;
                if (t.U8(row) == noClass)
                    break;
                h.Class = t.U8(row + 2) == noClass ? t.U8(row + 1) : t.U8(row + 1 + random.Next(2));
                h.HireLimit = Math.Clamp(h.HireLimit + (sbyte)t.Class(h.Class, 12), 3, 6);
                var troops = h.Troops;
                for (int column = 18; column < 24; column += 2)
                    if ((t.Class(h.Class, column) << 8 | t.Class(h.Class, column + 1)) is > 0 and var troop)
                        troops[troop - HeroRecord.FirstTroopClass] = true;
                for (int column = 24; column < 28; column++)
                    if (t.Class(h.Class, column) is var spell && spell != noClass)
                        h.Spells |= 1u << spell;
            }
            h.Level = random.Next(1, Growth.MaxLevel);
            h.MaxMp = Math.Min(99, h.MaxMp + 2 * chapter);
        }
    }

    /// <summary>The own side can hardly be beaten, so that the end of the story is seen.</summary>
    public void Strengthen()
    {
        foreach (var u in _battle.Units.Where(u => u[0].Exists))
        {
            bool ours = (u.Side & Friendly) != 0;
            (u.At, u.Df) = ours ? (99, 99) : (u.At / 2, u.Df / 2);
            if (Overwhelms && u.Id != Spares)
                foreach (var m in u.All.Where(m => m.Exists))
                    m.Hp = ours ? 10 : 1;
        }
    }

    static Cell Of(Member m) => new(m.X, m.Y);

    public async Task Turn(Director director)
    {
        Strengthen();           // those who came meanwhile as well
        foreach (var m in _battle.Units.SelectMany(u => u.All.Reverse()).ToList())
        {
            if (flow.Over)
                return;
            if (!Movement.Playable(_battle, Of(m)) || !TurnFlow.CanAct(m))
                continue;
            await director.Play(flow.Select(m));
            if (!flow.Over && TurnFlow.CanAct(m))
                await Order(director, m);
        }
    }

    async Task Order(Director director, Member m)
    {
        if (m.IsCommander && m.Hp < 8)
        {
            await director.Play(flow.Rest(m.Unit));
            return;
        }
        if (m.IsCommander && random.Next(3) == 0 && Summoning.HasRoom(_battle)
            && Summoning.Choices(_battle, m.Unit).Where(n => Summoning.CanCall(_battle, m.Unit, n)).ToList() is { Count: > 0 } monsters)
        {
            await director.Play(flow.Summon(m.Unit, monsters[random.Next(monsters.Count)]));
            return;
        }
        if (Spares == 0 && (m.IsCommander || m.Index == Unit.Monster) && random.Next(2) == 0 && await Magic(director, m))
            return;
        var cells = Movement.Range(_battle, m).Cells.ToList();
        var hits = cells.SelectMany(c => Combat.Targets(_battle, m, c).Select(t => (Cell: c, Target: t))).DistinctBy(h => h.Target).Where(h => Spares == 0 || h.Target.Unit.Id != Spares).ToList();
        var goal = Goal(m);
        if (Spares > 0 && m.IsCommander && _battle.Units.FirstOrDefault(u => u.Id == Spares && u.OnMap) is { } met)
            (goal, hits) = (Of(met[0]), []);        // to meet somebody may be what the scenario asks for
        bool wanders = _places.GetValueOrDefault(m.Unit) != null && m.IsCommander;
        if (hits.Count > 0 && !wanders)
        {
            var hit = hits.MaxBy(x => Combat.Forecast(_battle, m, x.Cell, x.Target) is var (a, d) ? a.Expected - d.Expected + (x.Target.IsCommander ? 2 : 0) : 0);
            flow.BeginMove();
            await Go(director, m, hit.Cell);
            await director.Play(flow.Attack(m, hit.Target));
            return;
        }
        if (goal is { } aim && Overwhelms && m.IsCommander)
        {
            // not in the rules: at once to the nearest place where he can stand, for ways can be long and full
            int type = _battle.TroopType(m);
            var free = AllCells.Where(c => Movement.Playable(_battle, c) && _battle.Tables.MoveCost(type, _battle.Ground.TerrainAt(c)) > 0
                && !_battle.Units.SelectMany(u => u.All).Any(o => o != m && o.Exists && o.Unit.OnMap && Of(o) == c)).ToList();
            if (free.Count > 0)
                TurnFlow.Put(m, free.MinBy(c => c.Distance(aim)));
        }
        else if (goal is { } to)
        {
            var far = Distances(m, to);
            await Go(director, m, cells.MinBy(c => far.GetValueOrDefault(c, 9999) * 100 + c.Distance(to)));
        }
        await director.Play(flow.Stay(m));
    }

    async Task Go(Director director, Member m, Cell to)
    {
        var from = Of(m);
        var way = Movement.Path(_battle, m, to);
        TurnFlow.Put(m, to);
        await director.Walk(m, from, way);
    }

    async Task<bool> Magic(Director director, Member m)
    {
        var known = Spells.Known(_battle, m).Where(s => Spells.CanPay(_battle, m, s)).ToList();
        if (known.Count == 0)
            return false;
        int spell = known[random.Next(known.Count)], range = Spells.Range(_battle, spell, m);
        if (spell == Spells.Teleport)
        {
            var ours = _battle.Units.Where(u => u.OnMap && u.Side == 1 && Of(u[0]).Distance(Of(m)) <= range).ToList();
            if (ours.Count == 0)
                return false;
            var sent = ours[random.Next(ours.Count)];
            if (Spells.TeleportCells(_battle, m, sent).ToList() is not { Count: > 0 } free)
                return false;
            await director.Play(flow.Send(m, sent, free[random.Next(free.Count)]));
            return true;
        }
        var places = AllCells.Where(c => Movement.Playable(_battle, c) && c.Distance(Of(m)) <= range && Spells.Reached(_battle, spell, m, c).Count > 0).ToList();
        if (places.Count == 0)
            return false;
        await director.Play(flow.Cast(m, spell, places.MaxBy(c => Spells.Reached(_battle, spell, m, c).Count)));
        return true;
    }

    IEnumerable<Cell> AllCells =>
        Enumerable.Range(0, _battle.Ground.Width * _battle.Ground.Height).Select(i => new Cell(i % _battle.Ground.Width, i / _battle.Ground.Width));

    /// <summary>A place where something happens, or the next enemy.</summary>
    Cell? Goal(Member m)
    {
        var others = _battle.Units.Where(e => e.OnMap && (e.Side & Hostile) != 0 && (e.Id != Spares || Spares == 0) && _battle.Ground.Inside(Of(e[0]))).Select(e => Of(e[0])).ToList();
        if (others.Count == 0)
            _visited.Clear();           // something is still to be done somewhere, perhaps by somebody else than before
        if (m.IsCommander && (explores && _battle.Save.Turn <= LastTurnOfExploring || others.Count == 0))
        {
            if (!_places.TryGetValue(m.Unit, out var place) || place == Of(m))
                _places[m.Unit] = place = SomePlace(m);
            if (place != null)
                return place;
        }
        else
            _places[m.Unit] = null;
        return others.Count == 0 ? null : others.MinBy(c => c.Distance(Of(m)));
    }

    /// <summary>Small places first: something is hidden there.</summary>
    Cell? SomePlace(Member m)
    {
        var areas = flow.Events.Scenario.Events.Conditions.Select((c, i) => (c, i)).Where(x => x.c.Table == ConditionTable.Place && !_visited.Contains(x.i))
            .Select(x => (x.i, V: x.c.Values)).Where(x => x.V[6] >= x.V[4] && x.V[7] >= x.V[5])
            .OrderBy(x => (x.V[6] - x.V[4] + 1) * (x.V[7] - x.V[5] + 1) * (_visited.Count == 0 ? random.NextDouble() : 1));
        foreach (var (i, v) in areas)           // flag, who, partner, distance, x1, y1, x2, y2
        {
            var c = new Cell(random.Next(v[4], v[6] + 1), random.Next(v[5], v[7] + 1));
            if (!Movement.Playable(_battle, c) || _battle.Tables.MoveCost(_battle.TroopType(m), _battle.Ground.TerrainAt(c)) == 0 || !Distances(m, c).ContainsKey(Of(m)))
                continue;
            _visited.Add(i);
            return c;
        }
        return null;
    }

    /// <summary>Movement points from every cell to the goal, over ground the figure can walk.</summary>
    Dictionary<Cell, int> Distances(Member m, Cell goal)
    {
        int type = _battle.TroopType(m);
        var far = new Dictionary<Cell, int> { [goal] = 0 };
        var queue = new PriorityQueue<Cell, int>([(goal, 0)]);
        while (queue.TryDequeue(out var c, out int here))
        {
            if (here > far[c])
                continue;
            int cost = _battle.Tables.MoveCost(type, _battle.Ground.TerrainAt(c));
            foreach (var n in Movement.Around(c))
                if (Movement.Playable(_battle, n) && _battle.Tables.MoveCost(type, _battle.Ground.TerrainAt(n)) > 0
                    && here + Math.Max(cost, 1) < far.GetValueOrDefault(n, int.MaxValue))
                    queue.Enqueue(n, far[n] = here + Math.Max(cost, 1));
        }
        return far;
    }
}
