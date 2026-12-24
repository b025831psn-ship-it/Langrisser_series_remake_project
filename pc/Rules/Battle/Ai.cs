namespace Langrisser.Rules;

/// <summary>
/// How the computer leads units (0x060281B4 and what follows; docs/program/05.md, "컴퓨터의 행동"). The orders come one by
/// one and the battle may change in between, by fights and events, which the next decision takes into account.
/// </summary>
public sealed partial class Ai
{
    // bits of Unit.AiBits
    internal const int GoToCell = 1, Hunt = 2, KeepDistance = 4, Led = 8, NoAttack = 0x10, PrefersTarget = 0x20, Slow = 0x40,
        IgnoresNonAttackers = 0x80;
    // Unit.Order: how his troops behave
    const int Charge = 1, Defend = 2, Manual = 3;
    const int WoundedHp = 7;

    readonly Battle _battle;
    readonly Unit _unit;
    /// <summary>
    /// 0x0602B09C: some of the bits and the mood of the troops are read only when the commander begins and when his troops
    /// do, so that what an event changes in between counts later.
    /// </summary>
    int _bits, _mood;
    bool _mayNotAttack;

    void ReadFlags()
    {
        (_bits, _mood) = (_unit.AiBits, Mood(_unit));
        _mayNotAttack = (_bits & NoAttack) != 0 || _mood == Defend;
    }
    /// <summary>
    /// Marked cells of the last search for a way or of the command range (bit 0x20 of the original's cells). A soldier looks
    /// for a target from where he stands only if his cell is marked. The marks stay when a unit is done, so that what the
    /// unit before did can decide what the next one does.
    /// </summary>
    HashSet<Cell> Marks
    {
        get => _battle.Cells.WayMarks;
        set => _battle.Cells.WayMarks = value;
    }

    /// <summary>Off only for comparing with a recording made without any range on the screen.</summary>
    readonly bool _showsCommandRange;

    Ai(Battle battle, Unit unit, bool showsCommandRange) =>
        (_battle, _unit, _showsCommandRange) = (battle, unit, showsCommandRange);

    /// <summary>
    /// 0x060281B4: the units of a side in their order. A charmed unit moves in the turn of its first side, a vampire in that
    /// of its new one. Led units wait for their leader.
    /// </summary>
    public static IEnumerable<Unit> Movers(Battle battle, int side)
    {
        foreach (var u in battle.Units)
            if (u.OnMap && ((u.Status & UnitStatus.Vampire) != 0 ? u.Side : u.HomeSide) == side && Leader(battle, u) == null)
                yield return u;
    }

    /// <summary>
    /// 0x06029BD4: the whole turn of one unit, together with the one it leads. `troopsOnly` is the pass for side 1 after the
    /// player's turn: only troops the player has not moved go.
    /// </summary>
    public static IEnumerable<Order> Act(Battle battle, Unit leader, bool troopsOnly = false, bool showsCommandRange = true)
    {
        // only in the leftovers from 93 on: somebody who stands nowhere; the original reads outside its tables
        if (!battle.Ground.Inside(Of(leader[0])))
            yield break;
        MarkEscorted(battle);
        foreach (var order in WholeTurn(battle, leader, troopsOnly, showsCommandRange))
            yield return order;
        battle.Cells.UnmarkEscorted();
    }

    static IEnumerable<Order> WholeTurn(Battle battle, Unit leader, bool troopsOnly, bool showsCommandRange)
    {
        var first = new Ai(battle, leader, showsCommandRange);
        Ai? second = null;
        if (!troopsOnly)
            foreach (var order in first.CommanderAndRest())
                yield return order;
        if (leader[0].Has(MemberState.Fallen))
            yield break;
        if (Mood(leader) != Manual && Array.Find(battle.Units, u => u.OnMap && Follows(battle, u, leader)) is { } led && led != leader)
        {
            // original: of several followers only the first one ever moves (does not happen in the game's own scenarios)
            second = new Ai(battle, led, showsCommandRange);
            if (!troopsOnly)
                foreach (var order in second.CommanderAndRest())
                    yield return order;
            if (led[0].Has(MemberState.Fallen) || leader[0].Has(MemberState.Fallen))
                yield break;
        }
        foreach (var order in first.Troops())
            yield return order;
        if (second != null)
            foreach (var order in second.Troops())
                yield return order;
    }

    // ------------------------------------------------------------ who is who

    /// <summary>
    /// The living unit this one stays with, if the AI bit is set. Original bug, put right by
    /// <see cref="Fixes.PartnerNumbers"/>: numbers from 128 on are never found.
    /// </summary>
    static Unit? Mate(Battle battle, Unit u, int bit)
    {
        if ((u.AiBits & bit) == 0 || u.AiPartner > 127 && !battle.Fixes[Fixes.PartnerNumbers])
            return null;
        return battle.Find(u.AiPartner) is { OnMap: true } p ? p : null;
    }

    /// <summary>The living unit that leads this one (0x0602BB08), or null.</summary>
    internal static Unit? Leader(Battle battle, Unit u) => Mate(battle, u, Led) is { } p && p != u ? p : null;

    static bool Follows(Battle battle, Unit u, Unit leader) => (u.AiBits & Led) != 0 && u.AiPartner == leader.Id
        && (leader.Id < 128 || battle.Fixes[Fixes.PartnerNumbers]);

    /// <summary>
    /// 0x06028368: units with the bit "led" are friends of everybody while a unit of the computer acts. Original bug, put
    /// right by <see cref="Fixes.PartnerNumbers"/>: also when they have no partner.
    /// </summary>
    internal static void MarkEscorted(Battle battle) => battle.Cells.MarkEscorted(battle.Units.Where(u => u.OnMap && IsLed(battle, u)));

    static bool IsLed(Battle battle, Unit u) =>
        (u.AiBits & Led) != 0 && (!battle.Fixes[Fixes.PartnerNumbers] || Leader(battle, u) != null);

    internal static bool TreatedAsFriend(Battle battle, Unit u, int side) => battle.Cells.Escorted.Contains(u) || (u.Side & side) != 0;

    static int Mood(Unit u) => u.CharmedFrom != 0 ? Charge : u.Order;
    static Cell Of(Member m) => Combat.Of(m);

    HashSet<Cell> CommandCells(Unit u)
    {
        var (center, range) = (Of(u[0]), Combat.CommandRange(_battle, u));
        var cells = new HashSet<Cell>();
        for (int y = center.Y - range; y <= center.Y + range; y++)
            for (int x = center.X - range; x <= center.X + range; x++)
                if (new Cell(x, y) is var c && c.Distance(center) < range && Movement.Playable(_battle, c))
                    cells.Add(c);
        return cells;
    }

    // ------------------------------------------------------------ the commander

    IEnumerable<Order> CommanderAndRest()
    {
        ReadFlags();
        var me = _unit[0];
        if (!me.Has(MemberState.Sleep | MemberState.Acted))
        {
            yield return new BeginOrder(_unit);
            if (_unit.OnMap && !me.Has(MemberState.Sleep | MemberState.Acted))
                foreach (var order in Commander())
                {
                    yield return order;
                    if (!_battle.StillFights(_unit))
                        yield break;
                }
        }
        if (_unit.OnMap && !me.Has(MemberState.Sleep | MemberState.Acted) && (me.Hp != 10 || _unit.Mp != _unit.MaxMp))
            yield return new RestOrder(_unit);
    }

    bool Done => !_unit.OnMap || _unit[0].Has(MemberState.Acted);

    /// <summary>0x0602992C. `stays` = he has a place to keep, `peaceful` = he attacks nobody where he stands.</summary>
    IEnumerable<Order> Commander()
    {
        var me = _unit[0];
        if (me.Hp <= WoundedHp)
        {
            yield return Spells.ChooseHealing(_battle, _unit) is { } heal ? new SpellOrder(_unit, heal.Spell, heal.At) : new RestOrder(_unit);
            yield break;
        }
        bool stays = false, peaceful = _mayNotAttack;

        if ((_unit.AiBits & GoToCell) != 0)
        {
            var goal = new Cell(_unit.AiGoalX, _unit.AiGoalY);
            if (Of(me) != goal)
                foreach (var order in Approach(goal, 0, stays, peaceful))
                    yield return order;
            stays = true;
            if (Done)
                yield break;
        }
        if ((_unit.AiBits & Hunt) != 0)
        {
            if (_battle.Find(_unit.AiTarget) is { OnMap: true } prey)
                foreach (var order in HuntDown(prey, stays, peaceful))
                    yield return order;
            if (Done)
                yield break;
        }
        foreach (int bit in new[] { KeepDistance, Led })
        {
            if (Mate(_battle, _unit, bit) is not { } partner)
                continue;
            peaceful |= bit == Led;
            if (Of(partner[0]).Distance(Of(me)) != _unit.AiDistance)
                foreach (var order in Approach(Of(partner[0]), _unit.AiDistance, stays, peaceful))
                    yield return order;
            stays = true;
            if (Done)
                yield break;
        }
        if (WantsToCast())
        {
            var spell = _unit.Mp != 0 ? Spells.Choose(_battle, _unit) : null;
            if (spell is { } s)
                yield return new SpellOrder(_unit, s.Spell, s.At);
            else if (_unit.MaxMp != 0 && _unit.Mp != _unit.MaxMp)
                yield return new RestOrder(_unit);
            if (spell != null || Done)
                yield break;
        }
        foreach (var order in stays ? FromHere(peaceful) : Freely())
            yield return order;
    }

    bool WantsToCast() => !_unit[0].Has(MemberState.Mute) && _unit.SpellChance != 0
        && _battle.Rng.Next(100) <= _unit.SpellChance && _unit.Spells != 0;

    /// <summary>0x0602A8E4: walks towards a place and strikes from there. The way is worked out even if he stays: its marks count.</summary>
    IEnumerable<Order> Approach(Cell goal, int distance, bool stays, bool peaceful)
    {
        var me = _unit[0];
        var to = Towards(me, goal, new Approaching(BesideTheWay: true, Distance: distance));
        if (stays || to == Of(me))
            yield break;
        yield return new MoveOrder(me, to);
        if (!_battle.StillFights(_unit))
            yield break;
        if (!peaceful && FindTarget(me, null, []) is { } t)
            yield return new AttackOrder(me, t.Target);
        me.Set(MemberState.Acted);
    }

    /// <summary>
    /// 0x0602ABxx: strikes from the way to the hunted unit, or walks towards it. Original bug, put right by
    /// <see cref="Fixes.AttackWithoutWalking"/>: if x and y of the chosen cell both equal his own x he strikes without walking.
    /// </summary>
    IEnumerable<Order> HuntDown(Unit prey, bool stays, bool peaceful)
    {
        var me = _unit[0];
        var goal = Of(prey[0]);
        var cells = WayCells(me, goal, new Approaching(BesideTheWay: true));
        if (FindTarget(me, prey, stays ? [] : cells) is not { } t)
        {
            foreach (var order in Approach(goal, 0, stays, peaceful))
                yield return order;
            yield break;
        }
        bool forgetsToWalk = t.From.X == me.X && t.From.Y == me.X && !_battle.Fixes[Fixes.AttackWithoutWalking];
        foreach (var order in Strike(me, t.From, t.Target, forgetsToWalk))
            yield return order;
    }

    IEnumerable<Order> Strike(Member m, Cell from, Member target, bool forgetsToWalk = false)
    {
        if (from != Of(m) && !forgetsToWalk)
            yield return new MoveOrder(m, from, Follows: !m.IsCommander);
        m = _battle.GoesOn(m);
        if (_battle.StillFights(m.Unit) && m.Alive && _battle.StillFights(target.Unit) && target.Alive)
            yield return new AttackOrder(m, target, forgetsToWalk ? from : null);
        m.Set(MemberState.Acted);
    }

    /// <summary>0x06028F60: any target in reach, else on to the nearest enemy. Without an enemy he does not even rest.</summary>
    IEnumerable<Order> Freely()
    {
        var me = _unit[0];
        var range = Stops(me, Movement.Spread(_battle, me, CommanderPoints()));
        if (FindTarget(me, null, range) is { } t)
        {
            foreach (var order in Strike(me, t.From, t.Target))
                yield return order;
            yield break;
        }
        if (NearestEnemy() is { } enemy)
        {
            bool upToHim = Leader(_battle, _unit) != null
                || (_unit.AiBits & (IgnoresNonAttackers | NoAttack)) == (IgnoresNonAttackers | NoAttack);
            var to = Towards(me, enemy, new Approaching(BesideTheWay: true, Distance: upToHim ? 0 : 1, ShortestOnly: false));
            if (to == Of(me))
                yield break;        // as near as he can get: he may still rest
            yield return new MoveOrder(me, to);
        }
        me.Set(MemberState.Acted);
    }

    IEnumerable<Order> FromHere(bool peaceful)
    {
        if (!peaceful && FindTarget(_unit[0], null, []) is { } t)
            foreach (var order in Strike(_unit[0], t.From, t.Target))
                yield return order;
    }

    /// <summary>0x0602B9E4: one point less while he has troops, half of it with the bit "slow".</summary>
    int CommanderPoints()
    {
        int points = Movement.StartValue(_battle, _unit[0]);
        if (points <= 1)
            return points;
        if ((_unit.AiBits & Slow) != 0)
            return points / 2;
        return HasTroops(_unit) ? points - 1 : points;
    }

    static bool HasTroops(Unit u) => u.All.Skip(1).Any(m => m.Alive);

    // ------------------------------------------------------------ the troops

    /// <summary>
    /// 0x06029F5C: healthy soldiers first. Everybody gets a second chance after all have had one, because places become free.
    /// </summary>
    IEnumerable<Order> Troops()
    {
        if (!_unit.OnMap || Mood(_unit) == Manual)
            yield break;
        ReadFlags();
        if (HasTroops(_unit))
            yield return new TroopsOrder(_unit);
        _mood = Mood(_unit);
        const MemberState cannot = MemberState.Acted | MemberState.Sleep | MemberState.Fallen;
        var skipped = _unit.All.Where(m => m.Has(cannot)).ToHashSet();
        foreach (bool firstRound in new[] { true, false })
        {
            var done = new HashSet<Member>(skipped);
            while (_unit.OnMap && _unit.All.Skip(1).Where(m => m.Exists && !done.Contains(m) && !m.Has(cannot) && m.Hp > 0)
                       .MaxBy(m => m.Hp) is { } next)
            {
                _battle.CommanderTakesOver = false;
                foreach (var order in Soldier(next, firstRound, done))
                    yield return order;
                done.Add(_battle.GoesOn(next));
            }
        }
    }

    IEnumerable<Order> Soldier(Member m, bool firstRound, HashSet<Member> done)
    {
        if (m.Hp > WoundedHp)
        {
            if (_mood == Charge && !_mayNotAttack && SoldierTarget(m) is { } t)
                return Strike(m, t.From, t.Target);
            if (firstRound && !RoomBesideCommander(m, done))
                return ToGoodLand(m);
        }
        return BesideCommander(m);
    }

    Aim? SoldierTarget(Member m)
    {
        Marks = CommandCells(_unit);
        var cells = Stops(m, Movement.Spread(_battle, m, Movement.StartValue(_battle, m)));
        cells.IntersectWith(Marks);
        var prey = (_unit.AiBits & Hunt) != 0 && _battle.Find(_unit.AiTarget) is { OnMap: true } p ? p : null;
        return cells.Count > 0 ? FindTarget(m, prey, cells) : null;
    }

    /// <summary>Are there enough free places for all who still have to go? The original counts the soldier himself twice.</summary>
    bool RoomBesideCommander(Member m, HashSet<Member> done)
    {
        _battle.Cells.Follow();
        var center = Of(_unit[0]);
        int Beside(Member x) => Of(x).Distance(center) == 1 ? 1 : 0;
        var waiting = _unit.All.Skip(1).Where(x => x.Exists && !done.Contains(x) && !x.Has(MemberState.Acted | MemberState.Fallen)).ToList();
        int places = Movement.Around(center).Count(c => !_battle.Cells.Taken(c)) + Beside(m) + waiting.Sum(Beside);
        return places != 0 && waiting.Count <= places;
    }

    /// <summary>0x0602A32C: the free cell beside the commander that is farthest away.</summary>
    IEnumerable<Order> BesideCommander(Member m)
    {
        var range = Stops(m, Movement.Spread(_battle, m, Movement.StartValue(_battle, m)));
        var me = Of(m);
        Cell? best = null;
        foreach (var c in Movement.Around(Of(_unit[0])))
            if (range.Contains(c) && (best == null || c.Distance(me) >= best.Value.Distance(me)))
                best = c;
        return best is { } b ? Settle(m, b) : ToGoodLand(m);
    }

    /// <summary>0x0602A704: the best terrain within the command range, leaving the cells beside the commander to others.</summary>
    IEnumerable<Order> ToGoodLand(Member m)
    {
        var steps = Movement.Spread(_battle, m, Movement.StartValue(_battle, m));
        Marks = CommandCells(_unit);
        var cells = Stops(m, steps);
        cells.IntersectWith(Marks);
        if (_mood == Defend || cells.Count == 0)
            return Settle(m, Towards(m, Of(_unit[0]), new Approaching(BesideTheWay: false, FreeGoal: true)));
        cells.ExceptWith(Movement.Around(Of(_unit[0])));
        Cell? best = null;
        (int, int) bestKey = default;
        foreach (var c in InReadingOrder(cells))
        {
            var key = (-Cover(m, c), steps[c]);
            if (best == null || key.CompareTo(bestKey) <= 0)
                (best, bestKey) = (c, key);
        }
        return best is { } b ? Settle(m, b) : [];
    }

    /// <summary>0x0602A654: goes there and strikes whoever can be reached.</summary>
    IEnumerable<Order> Settle(Member m, Cell to)
    {
        if (to == Of(m))
            yield break;
        yield return new MoveOrder(m, to, Follows: !m.IsCommander);
        m = _battle.GoesOn(m);
        if (!_battle.StillFights(m.Unit) || !m.Alive)
            yield break;
        var prey = (_unit.AiBits & Hunt) != 0 && _battle.Find(_unit.AiTarget) is { OnMap: true } p ? p : null;
        if (!_mayNotAttack && FindTarget(m, prey, []) is { } t)
            yield return new AttackOrder(m, t.Target);
        m.Set(MemberState.Acted);
    }

    int Cover(Member m, Cell c) => _battle.Tables.TerrainDefence(_battle.TroopType(m), _battle.Ground.TerrainAt(c));
    IEnumerable<Cell> InReadingOrder(IEnumerable<Cell> cells) => cells.OrderBy(c => c.Y * _battle.Ground.Width + c.X);

    HashSet<Cell> Stops(Member m, Steps steps) =>
        steps.Cells.Where(c => c == Of(m) || !_battle.Cells.Taken(c)).ToHashSet();
}
