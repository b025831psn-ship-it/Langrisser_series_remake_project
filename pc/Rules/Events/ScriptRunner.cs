namespace Langrisser.Rules;

// The interpreter (0x060280F4) and the commands that jump, keep flags or ask. docs/FORMATS.md lists all commands,
// docs/program/04.md and 05.md describe them exactly; tools/event_model.py is the same in Python, checked against the original.
public sealed partial class ScenarioEvents
{
    /// <summary>Stands for the unit that set off the event.</summary>
    const int TriggerUnit = 0x79;

    /// <summary>One command with its arguments; Values[0] is the number of the command.</summary>
    readonly struct Command(EventScript script, int address)
    {
        public int Address => address;
        public int this[int k] => script[address + k];
        public int U16(int k) => script.U16(address + k);
        public Cell Cell(int k) => new(this[k], this[k + 1]);
    }

    /// <summary>The next command, unless the present one jumps.</summary>
    int _next;

    /// <summary>For the tests that compare whole games with the original: the address of each command before it runs.</summary>
    internal Action<int>? CommandStarts { get; set; }

    /// <summary>Runs a script to its end or to the end of the scenario.</summary>
    public IEnumerable<Show> Run(int address)
    {
        for (_next = address; _script[_next] != EventScript.End;)
        {
            int length = _script.CommandLength(_next);
            if (length == 0)
                yield break;        // no such command: the original would crash
            CommandStarts?.Invoke(_next);
            var command = new Command(_script, _next);
            _next += length;
            foreach (var show in Execute(command))
                yield return show;
            if (Ended)
                yield break;
        }
    }

    IEnumerable<Show> Execute(Command c) => Battle.IsFirst && ExecuteOfFirst(c) is { } show ? show : ExecuteOfBoth(c);

    /// <summary>The commands that mean something else in Langrisser I; null for all others.</summary>
    IEnumerable<Show>? ExecuteOfFirst(Command c) => c[0] switch
    {
        0x41 or 0x42 => [new Tint(Darker: c[0] == 0x42, c[1], c[2], c[3])],
        0x44 => [],
        0x47 => Petrify(c[1]),
        0x48 => [new ShakeScreen()],
        0x50 => HidePlayers(),
        0x53 => [new GoddessScreen()],
        0x56 => FreePetrified(),
        0x57 => SendTroopsAway(c[1]),
        _ => null,
    };

    IEnumerable<Show> ExecuteOfBoth(Command c) => c[0] switch
    {
        0x00 => MoveView(c),
        0x02 => Speak(c),
        0x03 => GiveItem(c[1]),
        0x04 => JumpIf(!IsOnMap(c[1]), c.U16(2)),
        0x05 => JumpIf(IsOnMap(c[1]), c.U16(2)),
        0x06 => JumpIf(!Battle.Save.Progress[c[1]], c.U16(2)),
        0x07 => JumpIf(Battle.Save.Progress[c[1]], c.U16(2)),
        0x08 => SetFlag(Battle.Save.Progress, c[2], c[1] == 0),
        0x09 => JumpIf(!Battle.Save.Story[c[1]], c.U16(2)),
        0x0A => JumpIf(Battle.Save.Story[c[1]], c.U16(2)),
        0x0B => SetFlag(Battle.Save.Story, c[2], c[1] == 0),
        0x0C => SetMusic(forPlayer: c[1] == 1, c[2]),
        0x0D => EnterWithTroops(c),
        0x0E => Leave(c[1]),
        0x10 => SetValue(c),
        0x11 => SetAiBits(c, on: true),
        0x12 => SetAiBits(c, on: false),
        0x13 => Aftermath.ClearFallen(Battle),
        0x14 => Clear(c[1]),
        0x15 => Lose(),
        0x16 => Jump(c.U16(1)),
        0x17 => Call(c.U16(1)),
        0x18 => Return(),
        0x19 => JumpIf(State.Counter != c[1], c.U16(2)),
        0x1A => JumpIf(State.Counter == c[1], c.U16(2)),
        0x1B => Count(-State.Counter),
        0x1C => Count(c[1]),
        0x1D => AskYesOrNo(c),
        0x1E => EnterTroops(c[1]),
        0x1F => RestoreTiles(c),
        0x20 => RandomFlag(c),
        0x21 => SetOneTile(c),
        0x22 => SpreadFire(untilTurn: c[3]),
        0x23 => [new WhiteScreen(c[1] != 0, c[1] == 0 ? 0 : 4 * (c[1] - 1) + 1)],
        0x24 => GiveExperience(c[1], c.U16(2)),
        0x25 => CastAt(3, c[1], c.Cell(2)),
        0x26 => TeleportUnit(c),
        0x27 => JumpIf(!AllOnMap(c), c.U16(3 + c[2])),
        0x28 => RefreshCells(),
        0x29 => JumpIf(State.Trigger == null || ((State.Trigger.Status & UnitStatus.Talked) != 0 ? 1 : 0) != c[1], c.U16(2)),
        0x2A => FindWearer(c),
        0x2B => JumpIf(State.Trigger != null && State.Trigger.Id == c[2] == (c[1] != 0), c.U16(3)),
        0x2C => JumpUnlessValue(c),
        0x2D => HandOverHolyRod(),
        0x2E => ReplaceUnit(c[1], c[2]),
        0x2F => CollapseBridge(),
        0x30 => PlayMovie(c[1]),
        0x31 => UnsealLangrisser(),
        0x32 => [new Fade(c[1] != 0, c[1] == 0 ? 4 : c[1])],
        0x33 => PrepareVoices(c),
        0x34 => KeepCell(c[1]),
        0x35 => RestoreKeptCells(),
        0x36 => EnterAlone(c),
        0x37 => Hide(c[1], troopsOnly: c[2] != 0),
        0x38 => [new Fade(false, c[1])],
        0x39 => EmptyMap(),
        0x3A => ChangeSide(c[1], c[2]),
        0x3B => [new Sound(c[1])],
        0x3C => [new Voice(c.U16(1), c[3] != 0)],
        0x3D => [new CursorFollow(c[1] != 0)],
        0x3E => TurnUnit(c[1], c[2]),
        0x3F => WalkUnit(c),
        0x40 => RaiseValue(c[1], c[2]),
        0x41 => [new ShakeScreen()],
        0x42 => [new DimLayer(c[1] != 0)],
        0x43 => AskThree(c),
        0x44 => Battle.Find(c[1]) != null ? CastOnUnit(1, c[1], c[2]) : [],
        0x45 => Revive(c[1]),
        0x46 => [new Wait(c[1] + 1)],
        0x47 => SwitchMap(c[1], c[2]),
        0x48 => [new GoddessScreen()],
        0x49 => SetHeroByte(c[1], _ => c[2]),
        0x4A => SetHeroByte(c[1], old => old + c[2]),
        0x4B => OfferTroops(c[1]),
        0x4C => TeachHero(c[1]),
        0x4E => GiveMoney(c.U16(1)),
        0x4F => CelebrateVictory(),
        0x50 => SwitchColours(c[1]),
        0x51 => FightNow(c[1], c[2]),
        0x52 => [new StoryWindow(c[1], Battle.Save.TotalTurns)],
        0x53 => CastAt(4, c[1], c.Cell(2)),
        0x54 => CastOnUnit(2, c[1], c[2]),
        0x56 => HidePlayers(),
        _ => [],                    // 01, 0F, 4D and 55 do nothing
    };

    // --- jumps

    IEnumerable<Show> Jump(int address)
    {
        _next = address;
        return [];
    }

    IEnumerable<Show> JumpIf(bool condition, int address) => condition ? Jump(address) : [];

    IEnumerable<Show> Call(int address)
    {
        State.Calls.Push(_next);
        return Jump(address);
    }

    IEnumerable<Show> Return() => Jump(State.Calls.TryPop(out int back) ? back : _script.Length);

    /// <summary>Counter for loops; no scenario uses it.</summary>
    IEnumerable<Show> Count(int by)
    {
        State.Counter += by;
        return [];
    }

    /// <summary>
    /// 27: true when all units of the list are on the map. The first argument was meant to ask for troops as well, but the
    /// original looks at the commander every time.
    /// </summary>
    bool AllOnMap(Command c)
    {
        for (int k = 3; k < 3 + c[2]; k++)
        {
            if (c[k] == 255)
                return true;
            if (!IsOnMap(c[k]))
                return false;
        }
        return true;
    }

    /// <summary>2A: the commander of one side who wears a certain thing first and stands in an area becomes the trigger.</summary>
    IEnumerable<Show> FindWearer(Command c)
    {
        foreach (var u in Battle.Units)
        {
            var (x, y) = SignedCell(u[0]);
            if (u.Item1 != c[1] || !u.OnMap && !Battle.IsFirst || (sbyte)u.HomeSide != c[2] || x < c[3] || x > c[5] || y < c[4] || y > c[6])
                continue;
            State.Trigger = u;
            if (Battle.IsFirst)
                TakeAway(u, c[1]);
            return [];
        }
        return Jump(c.U16(7));
    }

    /// <summary>In Langrisser I he loses the thing. If it is not in the bag the original empties a 41st place, behind it.</summary>
    void TakeAway(Unit u, int item)
    {
        u.Item1 = 0;
        int place = Battle.Save.Bag.Find(item);
        Battle.Save.Bag[place >= 0 ? place : Bag.Size] = (0, Bag.Nobody);       // the save has room for it, and nothing reads it
    }

    /// <summary>
    /// 2C: jumps unless a byte of a unit has a value. Original bug: without such a unit it goes on reading at its own
    /// arguments, as if they were commands.
    /// </summary>
    IEnumerable<Show> JumpUnlessValue(Command c)
    {
        if (UnitOrTrigger(c[1]) is not { } u)
            return Jump(c.Address + 1);
        return JumpIf(c[2] < Unit.Size && u.Bytes[c[2]] != c[3], c.U16(4));
    }

    // --- flags

    static IEnumerable<Show> SetFlag(Flags flags, int number, bool on)
    {
        flags[number] = on;
        return [];
    }

    IEnumerable<Show> RandomFlag(Command c) => SetFlag(Battle.Save.Progress, c[1 + (Battle.Rng.Next() & 3)], true);

    // --- talking

    /// <summary>
    /// Original bug, put right by <see cref="Fixes.FallenSpeakers"/>: some scripts do not ask whether the speaker is still
    /// there, and somebody who fell and said his last words speaks again. His last words are said before he is taken away.
    /// </summary>
    IEnumerable<Show> Speak(Command c)
    {
        var voices = TakeVoices();
        if (Battle.Fixes[Fixes.FallenSpeakers] && (c[1] == TriggerUnit ? State.Trigger : Battle.Find(c[1])) is { FellHere: true })
            return [];
        return [new Say(LookAtSpeaker(c), c[5], voices)];
    }

    /// <summary>
    /// 0x060246DC, 0x060247E4: who speaks, with which face. If he can be seen he turns to somebody or into a direction.
    /// </summary>
    Speaker LookAtSpeaker(Command c)
    {
        const int palePlayer = 0xA7, paleEnemy = 0xA8, paleFriend = 0xA9;
        int id = c[1] == TriggerUnit ? State.Trigger?.Id ?? 0 : c[1];
        int face = c[3];
        if (face == 0 && State.Trigger is { } t)
            face = t.Face << 8 | t.SmallFace;
        if (id == 0)
            face = 0;
        var u = id != 0 && Battle.Save.Scenario < Battle.Edition.Questions ? Battle.Find(id) : null;
        var colour = u?.Side switch
        {
            1 => SpeakerColour.Player,
            3 => SpeakerColour.Friend,
            null => id switch
            {
                palePlayer => SpeakerColour.Player,
                paleEnemy => SpeakerColour.Enemy,
                paleFriend => SpeakerColour.Friend,
                _ => SpeakerColour.Player,
            },
            _ => SpeakerColour.Enemy,
        };
        Cell? at = null;
        if (u is { OnMap: true } && SignedCell(u[0]) is (> 0, > 0) p && p.X < Battle.Ground.Width && p.Y < Battle.Ground.Height
            && (c[4] != 0 || (IsVisible ?? Battle.Cursor.Sees)(new Cell(p.X, p.Y))))
        {
            at = new Cell(p.X, p.Y);
            Face(u, c[2]);
        }
        return new(u, id, face, colour, at);
    }

    /// <summary>33: the voices for the pages of the next text.</summary>
    IEnumerable<Show> PrepareVoices(Command c)
    {
        State.Voices = [.. Enumerable.Range(0, 6).Select(i => (int)(short)c.U16(1 + 2 * i))];
        return [];
    }

    IReadOnlyList<int> TakeVoices()
    {
        var voices = State.Voices;
        State.Voices = [];
        return voices;
    }

    IEnumerable<Show> AskYesOrNo(Command c)
    {
        var ask = new AskYesNo(LookAtSpeaker(c), c[5], TakeVoices());
        yield return ask;
        if (ask.Answer != 0)
            _next = c.U16(6);
    }

    IEnumerable<Show> AskThree(Command c)
    {
        var ask = new AskOfThree(LookAtSpeaker(c), [c[5], c[6], c[7]]);
        yield return ask;
        if (ask.Answer != 0)
            _next = c.U16(6 + 2 * ask.Answer);
    }

    // --- the end

    /// <summary>
    /// 14 (0x06025564): the script stops for good, and the flag of its condition stays off. The turns are written down
    /// under the number of the chapter, and the awakened Holy Rod (14) becomes an ordinary one (13) again.
    /// The sum of turns is read with a sign, so its limit does not work either; it would take 32767 turns to notice.
    /// </summary>
    IEnumerable<Show> Clear(int next)
    {
        var save = Battle.Save;
        int rod = save.Bag.Find(HolyRod);
        if (rod >= 0)
        {
            int owner = save.Bag[rod].Owner;
            save.Bag[rod] = (HolyRod - 1, owner);
            if (owner != Bag.Nobody && Battle.Find(owner) is { } u)
                u.Item1 = HolyRod - 1;
        }
        save.SetChapterTurns(Battle.Tables.Chapter(save.Scenario), save.Turn);
        int total = (short)save.TotalTurns + save.Turn;
        save.TotalTurns = total <= 0x10000 ? total : 0xFFFF;
        Outcome = new(EndKind.Cleared, next);
        return [new Cleared(next)];
    }

    IEnumerable<Show> Lose()
    {
        Outcome = new(EndKind.Lost, Battle.Save.Scenario);
        return [new GameOver()];
    }
}
