using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Langrisser.Rules;

namespace Langrisser.Rules.Tests;

/// <summary>
/// Compares Fight with tools/fight_model.py (fights written by tools/golden_fight.py) and checks the fixes. Needs files made
/// from the user's own disc in pc/data; without them the tests are skipped.
/// </summary>
public class FightTests
{
    const int StepLimit = 2000;
    static readonly string? DataFolder = FindDataFolder();
    static string TableFolder => Path.Combine(DataFolder!, "original");
    static string GoldenFile => Path.Combine(DataFolder ?? "", "golden", "fight.json.gz");

    static string? FindDataFolder()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "data", "original", "fight.bin")))
                return Path.Combine(d.FullName, "data");
        return null;
    }

    sealed class TablesFactAttribute : FactAttribute
    {
        public TablesFactAttribute()
        {
            if (DataFolder == null)
                Skip = "pc/data/original is missing (made by tools/pcdata.py from the user's disc)";
        }
    }

    sealed class GoldenFactAttribute : FactAttribute
    {
        public GoldenFactAttribute()
        {
            if (DataFolder == null || !File.Exists(GoldenFile))
                Skip = "pc/data/golden/fight.json.gz is missing (made by tools/golden_fight.py)";
        }
    }

    // ------------------------------------------------------------ the original's rules

    sealed record GoldenSide(int Cls, bool Troop, int Hp, int Hit, int Base, int Item1, int UnitId, bool CanStrike = true)
    {
        public FightSide ToSide() => new(Cls, Troop, Hp, Hit, Base, CanStrike, Item1: Item1, UnitId: UnitId);
    }

    sealed record GoldenFight(int N, GoldenSide[] Sides, int[]?[] Kinds, int Distance, int[] Terrains, int Seed, bool Animation,
        int Limit, bool Ended, int Steps, int[] Lost, int[][] Soldiers, int Rng, string[]? March, string[]? Trace);

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    static GoldenFight[] ReadGolden()
    {
        using var file = new GZipStream(File.OpenRead(GoldenFile), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<GoldenFight[]>(file, Json)!;
    }

    /// <summary>Some of the fights give classes other kinds of attack; the tables are put back afterwards.</summary>
    static void WithKinds(GameTables tables, GoldenFight g, Action<Fight, Rng> test, Fixes? fixes = null)
    {
        byte[] original = [.. tables.Fight];
        int rows = tables.Fight[2] | tables.Fight[3] << 8;
        for (int i = 0; i < 2; i++)
            g.Kinds[i]?.Select(k => (byte)k).ToArray().CopyTo(tables.Fight, rows + 8 * g.Sides[i].Cls + 4);
        var rng = new Rng(g.Seed);
        test(new Fight(tables, g.Sides[0].ToSide(), g.Sides[1].ToSide(), g.Distance, (g.Terrains[0], g.Terrains[1]), rng,
            g.Animation, fixes), rng);
        original.CopyTo(tables.Fight, 0);
    }

    [GoldenFact]
    public void FightsEndLikeTheModel()
    {
        var tables = GameTables.Load(TableFolder);
        var fights = ReadGolden();
        var wrong = new List<string>();
        foreach (var g in fights)
            WithKinds(tables, g, (fight, rng) =>
            {
                var result = fight.Play(g.Limit);
                string expected = Summary(g.Ended, g.Steps, g.Lost, g.Soldiers, g.Rng);
                string actual = Summary(result.Ended, fight.Time, [result.AttackerLost, result.DefenderLost],
                    fight.Soldiers.Select(m => m.Mount != null ? new[] { m.Hp, m.Strikes } : [m.Hp, m.Strikes, m.X, m.Y, m.Z]), rng.Value);
                if (expected != actual)
                    wrong.Add($"fight {g.N} kinds {fight.Soldiers[0].Kind} {fight.Soldiers[10].Kind}\n model {expected}\n here  {actual}");
            });
        Assert.True(fights.Length >= 1000);
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {fights.Length} differ\n{string.Join('\n', wrong.Take(5))}");
    }

    static string Summary(bool ended, int steps, int[] lost, IEnumerable<int[]> soldiers, int rng) =>
        $"{ended} steps {steps} lost {string.Join(',', lost)} rng {rng} | {string.Join(' ', soldiers.Select(s => string.Join(',', s)))}";

    [GoldenFact]
    public void EveryStepIsLikeTheModels()
    {
        var tables = GameTables.Load(TableFolder);
        var traced = ReadGolden().Where(g => g.Trace != null).ToArray();
        Assert.True(traced.Length >= 50);
        foreach (var g in traced)
            WithKinds(tables, g, (fight, rng) =>
            {
                foreach (var (digest, i) in g.March!.Select((d, i) => (d, i)))
                {
                    Assert.Equal(i < g.March!.Length - 1, fight.MarchIn());
                    AssertSame(digest, $"fight {g.N}, walking in, step {i}", fight, rng);
                }
                Assert.False(fight.MarchIn());
                foreach (string digest in g.Trace!)
                {
                    Assert.False(fight.Over);
                    fight.Step();
                    AssertSame(digest, $"fight {g.N}, step {fight.Time}", fight, rng);
                }
                Assert.Equal(g.Ended, fight.Over);
            });
    }

    static void AssertSame(string digest, string where, Fight fight, Rng rng)
    {
        string state = Describe(fight, rng);
        if (Convert.ToHexStringLower(MD5.HashData(Encoding.ASCII.GetBytes(state)))[..8] != digest)
            Assert.Fail($"{where} differs from the model (describe() in tools/golden_fight.py): {state}");
    }

    /// <summary>The same text as describe() in tools/golden_fight.py.</summary>
    static string Describe(Fight fight, Rng rng)
    {
        var parts = new List<string> { rng.Value.ToString() };
        foreach (var m in fight.Soldiers)
            parts.Add(string.Join(',', (int[])[m.Index, m.Hp, m.Strikes, .. m.Mount != null ? (int[])[] :
                [(int)m.State, Bit(m.JustEntered), Bit(m.HasCast), m.X, m.Y, m.Z, m.GoalX, m.GoalY, m.GoalZ, Bit(m.FacesLeft),
                 (int)m.Motion, m.Step, m.Speed, m.Clash, Bit(m.Charging), m.Incoming, m.Target?.Index ?? -1]]));
        foreach (var e in fight.Effects)
            parts.Add(string.Join(',', [e.Slot.ToString(), e is Film ? "Film" : e.Kind.ToString(), .. Values(e).Select(v => v.ToString())]));
        return string.Join(';', parts);

        static int Bit(bool b) => b ? 1 : 0;
        static int[] Values(Effect e) => e switch
        {
            Debris => [e.Y],
            Fragment => [e.X],
            SwarmPiece => [e.X, e.Y, e.Frame],
            Wave => [e.X, e.Frame],
            Beam or LightColumn or Film => [e.Frame],
            SkyBlast => [e.X, e.Y],
            Projectile or Fireball or HomingBolt or Lightning => [e.X, e.Y, e.Z],
            _ => [],
        };
    }

    // ------------------------------------------------------------ the fixes

    static readonly FightSide Asleep = new(173, true, 10, 60, 100, CanStrike: false);
    static FightSide TroopOf(int cls) => new(cls, true, 10, 60, 100);
    static FightSide CommanderOf(int cls) => new(cls, false, 10, 60, 100);

    static Fight Make(GameTables tables, FightSide a, FightSide d, Fixes? fixes, int seed = 1, bool animation = true,
        (int, int)? terrains = null) => new(tables, a, d, 1, terrains ?? (0, 0), new Rng(seed), animation, fixes);

    /// <summary>All classes with an attack that fly, or do not.</summary>
    static IEnumerable<FightSide> Everybody(GameTables tables, bool flying) =>
        from cls in Enumerable.Range(1, 254)
        where cls is not (190 or 210) && tables.Class(cls, 1) != 0 == flying && tables.Class(cls, 16) != 0
        select cls is >= 119 and < 190 ? TroopOf(cls) : CommanderOf(cls);

    [TablesFact]
    public void EndlessFightsStopAtTheLimit()
    {
        var result = Make(GameTables.Load(TableFolder), TroopOf(120), Asleep, null).Play(StepLimit);
        Assert.Equal(new FightResult(0, 0, Ended: false), result);
    }

    [TablesFact]
    public void SleepingFlyerIsShotAtWithTheFix()
    {
        var tables = GameTables.Load(TableFolder);
        int lost = 0, fights = 0;
        foreach (bool animation in (bool[])[true, false])
            foreach (var attacker in Everybody(tables, false).Concat(Everybody(tables, true)))
            {
                var result = Make(tables, attacker, Asleep, Fixes.Of(Fixes.SleepingFlyer), attacker.Class, animation).Play(StepLimit);
                Assert.True(result.Ended, $"class {attacker.Class} never ends");
                Assert.Equal(0, result.AttackerLost);
                lost += result.DefenderLost;
                fights++;
            }
        Assert.True(lost > 2 * fights, $"{lost} HP lost in {fights} fights");
    }

    [TablesFact]
    public void FlyersGoForSleepersOnTheGroundWithTheFix()
    {
        var tables = GameTables.Load(TableFolder);
        var sleeper = TroopOf(119) with { CanStrike = false };
        foreach (var flyer in Everybody(tables, true))
        {
            var fight = Make(tables, flyer, sleeper, Fixes.Of(Fixes.SleepingFlyer));
            Assert.True(fight.Play(StepLimit).Ended, $"class {flyer.Class} never ends");
        }
    }

    [TablesFact]
    public void LasersEndWithTheFix()
    {
        var tables = GameTables.Load(TableFolder);
        foreach (int a in (int[])[109, 225])
            foreach (int d in (int[])[109, 225])
                foreach (bool animation in (bool[])[true, false])
                {
                    Assert.False(Make(tables, CommanderOf(a), CommanderOf(d), null, 1, animation).Play(StepLimit).Ended);
                    var fight = Make(tables, CommanderOf(a), CommanderOf(d), Fixes.Of(Fixes.LaserAgainstLaser), 1, animation);
                    Assert.True(fight.Play(StepLimit).Ended);
                    Assert.InRange(fight.Time, 30, 300);
                    Assert.True(fight.Attacker.Lost > 0 && fight.Defender.Lost > 0);
                }
    }

    /// <summary>
    /// Whatever hangs among the random fights comes to an end. Not those with changed kinds of attack: runners there meet
    /// flyers they could never have to run after in the game.
    /// </summary>
    [GoldenFact]
    public void AllEndlessFightsEndWithTheFixes()
    {
        var tables = GameTables.Load(TableFolder);
        var hanging = new List<string>();
        foreach (var g in ReadGolden().Where(g => !g.Ended && g.Kinds is [null, null]))
            WithKinds(tables, g, (fight, _) =>
            {
                if (!fight.Play(StepLimit).Ended)
                    hanging.Add($"fight {g.N}: classes {g.Sides[0].Cls}, {g.Sides[1].Cls}, kinds {fight.Soldiers[0].Kind}, {fight.Soldiers[10].Kind}"
                        + $", can strike {g.Sides[1].CanStrike}, distance {g.Distance}, terrains {g.Terrains[0]}, {g.Terrains[1]}");
            }, Fixes.Of(Fixes.SleepingFlyer, Fixes.LaserAgainstLaser, Fixes.AttackerOnWall));
        Assert.True(hanging.Count == 0, $"{hanging.Count}\n{string.Join('\n', hanging.Take(60))}");
    }

    /// <summary>Terrain 7 is a castle; class 130 rides and cannot climb its wall.</summary>
    [TablesFact]
    public void AttackerOnWallCountsWithTheFix()
    {
        var tables = GameTables.Load(TableFolder);
        var walls = (from a in Enumerable.Range(0, 28)
                     from d in Enumerable.Range(0, 28)
                     where new Fight(tables, TroopOf(119), TroopOf(119), 1, (a, d), new Rng()).Stage.LeftBackground is >= 8 and <= 11
                     select (a, d)).ToArray();
        Assert.NotEmpty(walls);
        foreach (var terrains in walls)
        {
            var defending = Make(tables, TroopOf(119), TroopOf(130), null, terrains: terrains);
            var original = Make(tables, TroopOf(130), TroopOf(119), null, terrains: terrains);
            var corrected = Make(tables, TroopOf(130), TroopOf(119), Fixes.Of(Fixes.AttackerOnWall), terrains: terrains);
            Assert.All((Fight[])[defending, corrected], f => Assert.Equal(AttackStyle.Arrow, f.Soldiers[0].Style));
            Assert.All((Fight[])[defending, corrected], f => Assert.Equal(AttackStyle.Arrow, f.Soldiers[10].Style));
            Assert.Equal((AttackStyle.Cavalry, AttackStyle.Infantry), (original.Soldiers[0].Style, original.Soldiers[10].Style));
            Assert.True(corrected.Play(StepLimit).Ended);
        }
    }

    [TablesFact]
    public void FixesChangeNothingElse()
    {
        var tables = GameTables.Load(TableFolder);
        var all = Fixes.Of(Fixes.SleepingFlyer, Fixes.LaserAgainstLaser, Fixes.AttackerOnWall);
        foreach (var side in Everybody(tables, false).Concat(Everybody(tables, true)))
        {
            Fight a = Make(tables, side, TroopOf(119), null, 5), b = Make(tables, side, TroopOf(119), all, 5);
            Assert.Equal(a.Play(StepLimit), b.Play(StepLimit));
            Assert.Equal(a.Time, b.Time);
        }
    }

    // ------------------------------------------------------------ what a screen relies on

    [TablesFact]
    public void PlayAndSteppingAreTheSame()
    {
        var tables = GameTables.Load(TableFolder);
        foreach (int cls in (int[])[1, 54, 109, 13, 115, 130, 144, 172])
        {
            var side = cls is >= 119 and < 190 ? TroopOf(cls) : CommanderOf(cls);
            Fight played = Make(tables, side, TroopOf(119), null, 7), stepped = Make(tables, side, TroopOf(119), null, 7);
            var result = played.Play(StepLimit);
            int walked = 0;
            while (stepped.MarchIn())
                walked++;
            while (!stepped.Over)
                stepped.Step();
            Assert.True(walked > 10 && result.Ended);
            Assert.Equal((played.Time, result.AttackerLost, result.DefenderLost),
                (stepped.Time, stepped.Attacker.Lost, stepped.Defender.Lost));
        }
    }

    [TablesFact]
    public void RidersStayOnTheirMounts()
    {
        var fight = Make(GameTables.Load(TableFolder), CommanderOf(52), TroopOf(119), null);
        var (mount, rider) = (fight.Soldiers[0], fight.Soldiers[1]);
        Assert.Same(mount, rider.Mount);
        while (!fight.Over && mount.Hp > 0)
        {
            fight.Step();
            if (mount.Hp > 0)
                Assert.Equal((mount.X, mount.Y, true), (rider.X, rider.Y, rider.OnStage));
        }
    }
}
