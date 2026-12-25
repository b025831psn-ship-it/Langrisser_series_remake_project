namespace Langrisser.Rules;

/// <summary>"Turn n", or that the enemy's phase begins.</summary>
public sealed record PhaseBanner(Phase Phase, int Turn) : Show;
/// <summary>Soldiers who recovered beside their commander, or a commander who rested.</summary>
/// <param name="Rested">By an order, not at the beginning of a phase.</param>
public sealed record Recovered(IReadOnlyList<Member> Members, IReadOnlyList<int> HpBefore, bool Rested = false) : Show;
/// <summary>A unit of the computer's did nothing; the original only tells so at the slow game speed.</summary>
public sealed record Waited(Unit Unit) : Show;
/// <summary>The cursor goes to a unit of the computer's that begins to act, or to the hero as the player's turn begins.</summary>
public sealed record LookAt(Unit Unit) : Show;
/// <summary>A figure walked along a way; the last cell is where it stands now.</summary>
/// <param name="Follows">A soldier following his commander: the original's cursor and view do not go with him.</param>
public sealed record Marched(Member Member, Cell From, IReadOnlyList<Cell> Way, bool Follows = false) : Show;
/// <summary>A monster was called.</summary>
public sealed record Summoned(Member Monster) : Show;
/// <summary>A unit that was sent away with Teleport stands in its new place.</summary>
public sealed record Arrived(Member Caster, Unit Unit) : Show;
/// <summary>
/// Two figures fight. The screen may step through <see cref="Fight"/>; whatever it leaves is worked out afterwards, so it
/// can also ignore it. The HP in the units change after this record.
/// </summary>
public sealed record FightScene(Member Attacker, Member Defender, Fight Fight) : Show;
/// <summary>The fight is over and its HP are in the units.</summary>
public sealed record FightResultShown(Member Attacker, Member Defender, FightResult Result) : Show;

/// <summary>
/// Leads a battle from the first turn to its end (0x06020020). The screen calls one method for each thing the player does and
/// goes through the records it returns; after each of them it asks <see cref="Over"/>.
/// </summary>
public sealed class TurnFlow(Battle battle, ScenarioEvents events)
{
    const int PlayersSides = 3, EnemySides = 12, Leader = 1;

    public Battle Battle => battle;
    public ScenarioEvents Events => events;
    MapCursor Cursor => battle.Cursor;
    public bool Over => events.Outcome.Kind != EndKind.GoesOn;
    /// <summary>Whether fights are played with the scene: it lets a few things happen in another order, as in the original.</summary>
    public bool FightScenes { get; set; } = true;

    // ------------------------------------------------------------ phases

    /// <summary>The player's phase begins. `loaded`: right after loading a battle, when all this has already happened.</summary>
    public IEnumerable<Show> BeginTurn(bool loaded = false)
    {
        Cursor.Hide();
        yield return new PhaseBanner(Phase.Player, battle.Save.Turn);
        Cursor.Show();
        if (!loaded)
            foreach (var show in events.PhaseStarts(Phase.Player))
                yield return show;
        if (battle.Find(Leader) is { OnMap: true } hero)
        {
            Cursor.MoveTo(hero[0]);
            Cursor.Look();
            yield return new LookAt(hero);
        }
        if (loaded)
            yield break;
        foreach (var show in StartOfPhase(PlayersSides))
            yield return show;
    }

    IEnumerable<Show> StartOfPhase(int sides)
    {
        if (Over)
            yield break;
        var before = battle.Units.SelectMany(u => u.All).ToDictionary(m => m, m => m.Hp);
        var healed = Turns.Start(battle, sides);
        if (healed.Count > 0)
            yield return new Recovered(healed, [.. healed.Select(m => before[m])]);
        foreach (var show in Settle())
            yield return show;
    }

    /// <summary>
    /// The player ends the turn: troops not yet moved act by themselves, then the friends, then the enemies, and the next
    /// turn begins.
    /// </summary>
    public IEnumerable<Show> EndTurn()
    {
        Cursor.Hide();              // the menu
        Cursor.Choose(null);
        Cursor.Show();
        foreach (var show in ComputerSide(1).Concat(ComputerSide(3)))
            yield return show;
        if (Over)
            yield break;
        Cursor.Hide();
        yield return new PhaseBanner(Phase.Enemy, battle.Save.Turn);
        Cursor.Show();
        foreach (var show in events.PhaseStarts(Phase.Enemy).Concat(StartOfPhase(EnemySides))
                     .Concat(ComputerSide(4)).Concat(ComputerSide(8)))
            yield return show;
        if (Over)
            yield break;
        battle.Save.Turn++;
        foreach (var show in BeginTurn())
            yield return show;
    }

    // ------------------------------------------------------------ the player's actions

    /// <summary>Whether the player leads this figure and it can still do something (0x06039190).</summary>
    public static bool CanAct(Member m) => m.Unit.OnMap && m.Alive && m.Unit.Side == 1
        && (m.Unit.Status & UnitStatus.Vampire) == 0 && !m.Has(MemberState.Acted | MemberState.Sleep | MemberState.Petrified);

    /// <summary>The player picks a figure. Commanders may set off an event, also if they have acted.</summary>
    public IEnumerable<Show> Select(Member m)
    {
        Cursor.MoveTo(m);
        Cursor.Choose(m.Unit);
        if (m.IsCommander && m.Unit.Side == 1)
            foreach (var show in events.UnitActs(m.Unit).Concat(Settle()))
                yield return show;
        Cursor.Hide();              // the menu of the unit
        Cursor.Show();
    }

    /// <summary>
    /// Sets a figure on a cell of its range without any consequence, so that the player can still take it back.
    /// <see cref="Stay"/> or <see cref="Attack"/> make it final.
    /// </summary>
    public static void Put(Member m, Cell to) => (m.X, m.Y) = (to.X, to.Y);

    /// <summary>0x06020918, when the player begins to move somebody: the marks of the sides are made anew.</summary>
    public void BeginMove() => battle.Cells.RenewSides();

    /// <summary>A move without an attack is confirmed. After what it sets off, the cursor returns to where the figure went.</summary>
    public IEnumerable<Show> Stay(Member m)
    {
        battle.Cells.RenewSides();
        m.Set(MemberState.Acted);
        Cursor.MoveTo(m);
        Cursor.ShowRange(m.Unit);
        return events.AfterMove().Concat(Return(Combat.Of(m))).Concat(Settle());
    }

    IEnumerable<Show> Return(Cell to)
    {
        if (Over || Cursor.At == to)
            yield break;
        Cursor.MoveTo(to);
        yield return new MoveCursor(to);
    }

    /// <summary>An attack, with or without a move before it (<see cref="BeginMove"/>).</summary>
    public IEnumerable<Show> Attack(Member attacker, Member defender) => Fight(attacker, defender, byPlayer: true).Concat(Settle());

    public IEnumerable<Show> Cast(Member caster, int spell, Cell at) => CastSpell(caster, spell, at, byPlayer: true).Concat(Settle());

    /// <summary>Spell 20: sends a unit of the player's side to another place.</summary>
    public IEnumerable<Show> Send(Member caster, Unit sent, Cell to)
    {
        Cursor.MoveTo(sent[0]);     // the player pointed at the unit before pointing at the place
        battle.Cells.Follow();
        battle.Cells.Vanish(sent);
        ScenarioStart.TakeAway(battle, sent, inBattle: true);
        Placement.SetDownUnit(battle, sent, to.X, to.Y);
        Placement.Enter(battle, sent, byTeleport: true);
        battle.Cells.Remember();
        caster.Unit.Mp = Math.Max(0, caster.Unit.Mp - battle.Tables.Spell(Spells.Teleport).Mp);
        caster.Set(MemberState.Acted);
        Cursor.MoveTo(sent[0]);
        Cursor.HideAnew();
        yield return new Arrived(caster, sent);
        foreach (var show in events.AfterSpell().Concat(Settle()))
            yield return show;
    }

    /// <summary>What the search costs; it is not one of the original's spells and never in the computer's hands.</summary>
    public const int SearchMp = 6;

    /// <summary>All places of the map that still hide something become known, for the rest of the scenario.</summary>
    public IEnumerable<Show> Search(Unit by)
    {
        by.Mp = Math.Max(0, by.Mp - SearchMp);
        by[0].Set(MemberState.Acted);
        events.State.Searched = true;
        yield return new PlacesFound(by[0], [.. events.HiddenPlaces()]);
        foreach (var show in Settle())
            yield return show;
    }

    public IEnumerable<Show> Summon(Unit master, int monster)
    {
        var called = Summoning.Call(battle, master, monster);
        Cursor.HideAnew();
        yield return new Summoned(called);
        Cursor.Show();
        foreach (var show in events.AfterSpell())
            yield return show;
        foreach (var show in Settle())
            yield return show;
    }

    public IEnumerable<Show> Rest(Unit u)
    {
        int before = u[0].Hp;
        Turns.Rest(u);
        yield return new Recovered([u[0]], [before], Rested: true);
    }

    /// <summary>What happens between two actions: the defeated leave the map and levels rise.</summary>
    /// <param name="troopFought">a troop of the computer has fought: its next order (0x0602A17C) comes while
    /// the main program waits for the first time, and sends the cursor back to where it is. Where nobody is left
    /// to remove, that first wait is the cursor's way to whoever rises, which ends after one step.</param>
    IEnumerable<Show> Settle(bool troopFought = false)
    {
        if (Over)
            yield break;
        foreach (var show in Aftermath.ClearFallen(battle).Concat(Growth.LevelUps(battle)))
        {
            Cursor.SeeGrowth(show, stopped: troopFought);
            troopFought = false;
            yield return show;
        }
    }

    // ------------------------------------------------------------ fights and spells

    IEnumerable<Show> Fight(Member attacker, Member defender, bool byPlayer, Cell? meantFrom = null)
    {
        if (byPlayer)
            AimAt(attacker, defender);
        if (byPlayer)
            events.State.SceneFrom = null;
        events.State.SceneTo = null;
        foreach (var show in events.BeforeFight(attacker, defender))
            yield return show;
        if (!byPlayer)
            AimAt(attacker, defender);
        if (Over)
            yield break;
        if (battle.StillFights(attacker.Unit) && battle.StillFights(defender.Unit) && attacker.Alive && defender.Alive)
        {
            var left = battle.Fixes[Fixes.CounterAfterScene] ? (null, null) : (events.State.SceneFrom, events.State.SceneTo);
            var fight = Combat.Begin(battle, attacker, defender, FightScenes, left.Item1 ?? meantFrom, meantAt: left.Item2);
            yield return new FightScene(attacker, defender, fight);
            var result = fight.Play();
            Combat.Finish(attacker, defender, result);
            yield return new FightResultShown(attacker, defender, result);
            Aftermath.AfterFight(battle, attacker, defender);
            Cursor.ShowRangeHere();
        }
        attacker.Set(MemberState.Acted);
        foreach (var show in events.AfterFight(attacker, defender, byPlayer))
            yield return show;
    }

    void AimAt(Member attacker, Member defender)
    {
        Go(attacker);
        Go(defender);
    }

    void Go(Member m)
    {
        Cursor.MoveTo(m);
        Cursor.Look();
    }

    /// <summary>0x0602857C: a cursor that is there already does not look again whose range to show.</summary>
    void GoOver(Member m)
    {
        if (Cursor.At != Combat.Of(m))
            Go(m);
    }

    /// <summary>Events treat three spells like an attack on the figure at the chosen place.</summary>
    static bool CountsAsAttack(int spell) => spell is Spells.Thunder or Spells.Mute or Spells.Zone;

    IEnumerable<Show> CastSpell(Member caster, int spell, Cell at, bool byPlayer)
    {
        Cursor.MoveTo(at);
        var aimedAt = CountsAsAttack(spell) ? battle.At(at) : null;
        if (aimedAt != null)
            foreach (var show in events.BeforeFight(caster, aimedAt))
                yield return show;
        if (Over || !caster.Unit.OnMap)
            yield break;
        Cursor.HideAnew();
        yield return Spells.Cast(battle, spell, caster, at, byPlayer);
        if (aimedAt != null)
            foreach (var show in events.AfterFight(caster, aimedAt, byPlayer: false))
                yield return show;
        foreach (var show in events.AfterSpell())
            yield return show;
    }

    // ------------------------------------------------------------ the computer

    IEnumerable<Show> ComputerSide(int side)
    {
        // a unit may be added or change sides while others act, so the list is looked at anew each time
        for (int i = 0; i < battle.Units.Length && !Over; i++)
        {
            var unit = battle.Units[i];
            if (!Ai.Movers(battle, side).Contains(unit))
                continue;
            foreach (var show in Settle())
                yield return show;
            bool waits = true;
            foreach (var order in Ai.Act(battle, unit, troopsOnly: side == 1))
            {
                waits &= order is BeginOrder;
                foreach (var show in CarryOut(order).Concat(Settle(order is AttackOrder { Member.IsCommander: false })))
                    yield return show;
                if (Over)
                    yield break;
            }
            if (battle.IsFirst)
                battle.Cells.RenewSides();      // 0x06026724 of LANG1.BIN: whom "Stone" has hit gets his mark only now
            if (waits)
                yield return new Waited(unit);
        }
        if (!Over)
            Turns.MakeReady(battle);
    }

    /// <summary>The order before this one was a walk, so what its events left behind still counts.</summary>
    bool _walked;

    IEnumerable<Show> CarryOut(Order order)
    {
        if (!(_walked && order is AttackOrder))
            events.State.SceneFrom = null;
        _walked = order is MoveOrder;
        switch (order)
        {
            case BeginOrder begin:
                yield return new LookAt(begin.Unit);
                foreach (var show in events.UnitActs(begin.Unit))
                    yield return show;
                break;
            case TroopsOrder troops:
                GoOver(troops.Unit[0]);
                break;
            case MoveOrder move:
                var from = Combat.Of(move.Member);
                var way = Movement.Path(battle, move.Member, move.To);
                if (!move.Follows)
                {
                    GoOver(move.Member);
                    Cursor.MoveTo(move.To);
                    Cursor.Look();
                }
                Put(move.Member, move.To);
                Cursor.ShowRange(move.Member.Unit);
                Cursor.Look();
                yield return new Marched(move.Member, from, way.Count > 0 ? way : [move.To], move.Follows);
                foreach (var show in events.AfterMove())
                    yield return show;
                break;
            case AttackOrder attack:
                GoOver(attack.Member);
                foreach (var show in Fight(attack.Member, attack.Target, byPlayer: false, attack.MeantFrom))
                    yield return show;
                break;
            case SpellOrder spell:
                GoOver(spell.Unit[0]);
                foreach (var show in CastSpell(spell.Unit[0], spell.Spell, spell.At, byPlayer: false))
                    yield return show;
                break;
            case RestOrder rest:
                GoOver(rest.Unit[0]);
                foreach (var show in Rest(rest.Unit))
                    yield return show;
                break;
        }
    }
}
