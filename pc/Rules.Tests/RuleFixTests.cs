namespace Langrisser.Rules.Tests;

/// <summary>The corrected bugs of events, experience, loot and money, each with the original behaviour beside it.</summary>
public class RuleFixTests
{
    const int Hero = 1, Friend = 5, Enemy = 0x31, ScriptAddress = 0;

    static Battle NewBattle(int fix, bool on)
    {
        var save = ScenarioStart.NewGame(GameData.Tables);
        save.Scenario = 1;
        var units = Enumerable.Range(0, Battle.UnitCount).Select(i => new Unit { Slot = i, Status = UnitStatus.OffMap }).ToArray();
        const int size = 20;
        var battle = new Battle(GameData.Tables, save, units, new Ground(size, size, new byte[size * size], new byte[size * size]), new Rng(),
            on ? Fixes.Of(fix) : Fixes.None);
        Put(battle, 0, Hero, 1, save.Hero(Hero).Class);
        Put(battle, 1, Friend, 1, save.Hero(Friend).Class);
        Put(battle, 2, Enemy, 4, 1);
        return battle;
    }

    static void Put(Battle battle, int slot, int id, int side, int cls)
    {
        var u = battle.Units[slot];
        (u.Id, u.Side, u.Status, u.Level) = (id, side, 0, 1);
        (u[0].Class, u[0].Hp, u[0].X, u[0].Y) = (cls, 10, 3 + 2 * slot, 3);
        if (SaveData.IsHero(id))
            u.Mp = u.MaxMp = battle.Save.Hero(id).MaxMp;
    }

    /// <summary>0x0601CF98: equipment brings a value to 99 at most, resistance to 100; spells come on top of it only in a fight.</summary>
    [GameDataFact]
    public void EquipmentStopsAt99()
    {
        var battle = NewBattle(0, false);
        var u = battle.Units[0];
        var at = new Cell(u[0].X, u[0].Y);
        (u.At, u.Df, u.Item1, u.Item2) = (95, 96, 25, 0);              // AT +10, DF +10
        Assert.Equal((99, 99), Combat.Values(battle, u[0], at) is var v ? (v.At, v.Df) : default);
        u.Status = UnitStatus.Attack2;
        Assert.Equal(104, Combat.Values(battle, u[0], at).At);
        Assert.Equal(99, Combat.Shown(battle, u).At);
        (u.Status, u.At, u.Item1) = (0, 90, 5);                        // AT +6
        Assert.Equal(96, Combat.Values(battle, u[0], at).At);
        Assert.Equal(100, battle.Tables.WithItems(28, 13, 8, 95));      // resistance +20, +30
    }

    /// <summary>0x06020918: after the events of a move the cursor is back on whoever moved.</summary>
    [GameDataFact]
    public void CursorReturnsAfterMove()
    {
        // tables 0, 1, 2 and 4 are empty; table 3: whoever is commander of the player anywhere sets off the script behind it
        byte[] script = [23, 0, 23, 0, 23, 0, 12, 0, 23, 0, 23, 0, 1, 0xF0, 0, 0, 0, 0, 19, 19, 24, 0, 0xFF, 0xFF, /* cursor to */ 0, 0xFF, 15, 12, 0xFF];
        var battle = NewBattle(0, false);
        var m = battle.Units[0][0];
        var flow = new TurnFlow(battle, new ScenarioEvents(battle, GameData.Scenario(1), new EventScript(script)));
        battle.Cells.Rebuild();
        var ways = new List<Cell>();
        flow.Stay(m).Run(show =>
        {
            if (show is MoveCursor c)
                ways.Add(c.To);
        });
        Assert.Equal([new(15, 12), Combat.Of(m)], ways);
        Assert.Equal(Combat.Of(m), battle.Cursor.At);
    }

    /// <summary>Runs script commands with a trigger; the event section has no conditions.</summary>
    static ScenarioEvents RunScript(Battle battle, Unit trigger, params byte[] commands)
    {
        var events = new ScenarioEvents(battle, GameData.Scenario(1), new EventScript([.. commands, 0xFF]));
        events.State.Trigger = trigger;
        events.Run(ScriptAddress).Run(show =>
        {
            if (show is AskClass q)
                q.Answer = 0;
        });
        return events;
    }

    [GameDataFact]
    public void MpFromEventsRaiseTheMaximumToo()
    {
        foreach (bool on in new[] { false, true })
        {
            var battle = NewBattle(Fixes.MpGiftMaximum, on);
            var u = battle.Units[0];
            (int mp, int max, int saved) = (u.Mp, u.MaxMp, battle.Save.Hero(Hero).MaxMp);
            RunScript(battle, u, 0x40, 86, 3);
            Assert.Equal(mp + 3, u.Mp);
            Assert.Equal(max + (on ? 3 : 0), u.MaxMp);
            Assert.Equal(saved + (on ? 3 : 0), battle.Save.Hero(Hero).MaxMp);
        }
    }


    [GameDataFact]
    public void NoExperienceIsLost()
    {
        const int amount = 300;
        foreach (bool on in new[] { false, true })
        {
            var battle = NewBattle(Fixes.LostExperience, on);
            int Need(int cls) => 8 * battle.Tables.Class(cls, 16);
            var u = battle.Units[2];                        // an enemy: he never changes his class, so each level costs the same
            u[0].Class = Enumerable.Range(1, 0x76).First(cls => Need(cls) is > 40 and < 100 && 255 % Need(cls) != 0);
            int need = Need(u[0].Class);
            RunScript(battle, u, 0x24, Enemy, amount & 255, amount >> 8);
            int gained = need * (u.Level - 1) + u.Exp;
            Assert.True(on ? gained == amount : gained < amount, $"{gained} of {amount}");
        }
    }

    [GameDataFact]
    public void ExperienceEndsWhenNoLevelIsLeft()
    {
        var battle = NewBattle(Fixes.LostExperience, true);
        var u = battle.Units[2];
        u.Level = Growth.MaxLevel;
        RunScript(battle, u, 0x24, Enemy, 0xFF, 0xFF);
        Assert.Equal((Growth.MaxLevel, 255), (u.Level, u.Exp));
    }

    [GameDataFact]
    public void MoneyStopsAtItsLimit()
    {
        foreach (bool on in new[] { false, true })
        {
            var battle = NewBattle(Fixes.MoneyLimit, on);
            battle.Save.Money = 65500;
            RunScript(battle, battle.Units[0], 0x4E, 100, 0);
            Assert.Equal(on ? 65535 : 65600 - 65536, battle.Save.Money);
        }
    }

    [GameDataFact]
    public void LivingUnitsAreNotLooted()
    {
        foreach (bool on in new[] { false, true })
        {
            var battle = NewBattle(Fixes.LootFromLiving, on);
            var u = battle.Units[2];
            (u.Item1, u.Kills) = (3, 2);
            Aftermath.Loot(battle).Run();
            Assert.Equal(on ? 3 : 0, u.Item1);
            Assert.Equal(on ? -1 : 0, battle.Save.Bag.Find(3));
            u[0].Hp = 0;
            Aftermath.Loot(battle).Run();
            Assert.Equal((0, 0), (u.Item1, battle.Save.Bag.Find(3)));
        }
    }

    [GameDataFact]
    public void AVampiresVictimIsCountedAsDefeated()
    {
        foreach (bool on in new[] { false, true })
        {
            var battle = NewBattle(Fixes.VampireDeathCount, on);
            var (victim, lord) = (battle.Units[1], battle.Units[2]);
            lord[0].Class = Aftermath.VampireLord;
            victim[0].Hp = 0;
            Aftermath.AfterFight(battle, lord[0], victim[0]);
            Assert.Equal(on ? 1 : 0, battle.Save.Hero(Friend).Defeats);
            Aftermath.ClearFallen(battle).Run();
            Assert.Equal((Aftermath.Vampire, 4, true), (victim[0].Class, victim.Side, victim.OnMap));
        }
    }

    [GameDataFact]
    public void TheFirstRowOfAFullBagIsHonoured()
    {
        const int treasure = 13, ordinary = 3;
        foreach (bool on in new[] { false, true })
        {
            var battle = NewBattle(Fixes.FullBag, on);
            var bag = battle.Save.Bag;
            for (int i = 0; i < Bag.Size; i++)
                bag[i] = (ordinary, Bag.Nobody);
            Bag.Add(battle, treasure).Run(show =>
            {
                var ask = Assert.IsType<AskDiscard>(show);
                Assert.Equal(0, ask.Rows[0]);       // the new item is not offered
                ask.Answer = 0;
            });
            Assert.Equal(on, bag.Find(treasure) >= 0);
        }
    }

    [GameDataFact]
    public void ABagFullOfWornThingsTakesATreasureWithTheFix()
    {
        const int treasure = 13, ordinary = 3;
        foreach (bool on in new[] { false, true })
        {
            var battle = NewBattle(Fixes.FullBag, on);
            battle.Units[1].Item1 = ordinary;
            for (int i = 0; i < Bag.Size; i++)
                battle.Save.Bag[i] = (ordinary, Friend);
            Bag.Add(battle, treasure).Run(show => ((AskDiscard)show).Answer = 0);
            Assert.Equal(on, battle.Save.Bag.Find(treasure) >= 0);
            Assert.Equal(on ? 0 : ordinary, battle.Units[1].Item1);
        }
    }

    [GameDataFact]
    public void TheFallenAreSilentWithTheFix()
    {
        byte[] script = [0x02, Friend, 0, 1, 0, 25, 0xFF];
        foreach (bool on in new[] { false, true })
        {
            var battle = NewBattle(Fixes.FallenSpeakers, on);
            int Lines()
            {
                int said = 0;
                new ScenarioEvents(battle, GameData.Scenario(1), new EventScript(script)).Run(ScriptAddress).Run(show => said += show is Say ? 1 : 0);
                return said;
            }
            var friend = battle.Units[1];
            friend[0].Hp = 0;
            Assert.Equal(1, Lines());                   // the last words
            friend[0].Set(MemberState.Fallen);
            Assert.Equal(on ? 0 : 1, Lines());
            friend[0].Hp = 10;
            Assert.Equal(1, Lines());                   // only not on the map: a voice from elsewhere
        }
    }

    [GameDataFact]
    public void AQuestionNeedsAnAnswer()
    {
        var battle = NewBattle(0, false);
        var events = new ScenarioEvents(battle, GameData.Scenario(1), new EventScript([0x1D, 0, 0xF5, 0, 0, 1, 8, 0, 0xFF]));
        Assert.Throws<InvalidOperationException>(() => events.Run(ScriptAddress).Run());
    }
}
