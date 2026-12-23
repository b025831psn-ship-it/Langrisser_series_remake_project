using System.IO.Compression;
using System.Text.Json;

namespace Langrisser.Rules.Tests;

/// <summary>
/// The computer's turns, spells and phases against tools/golden_battle.py: the same random battles, played by the models that
/// were compared with the original program. All fixes are off here.
/// </summary>
public class BattleTests
{
    static readonly Lazy<JsonElement> Golden = new(() =>
    {
        using var zip = new GZipStream(File.OpenRead(GameData.BattleCases), CompressionMode.Decompress);
        return JsonDocument.Parse(zip).RootElement;
    });

    static Battle Load(JsonElement c)
    {
        var g = Golden.Value;
        var layer = GameData.Scenario(1).Map();
        Assert.Equal(g.GetProperty("tile").GetString(), Convert.ToHexStringLower(layer.Tile));
        var raw = Convert.FromHexString(c.GetProperty("units").GetString()!);
        var units = Enumerable.Range(0, 20).Select(i => new Unit(raw.AsSpan(104 * i, 104))).ToArray();
        int seed = c.TryGetProperty("seed", out var s) ? s.GetInt32() : 0;
        return new Battle(GameData.Tables, new SaveData(), units, layer.NewGround(), new Rng(seed));
    }

    static string Raw(Battle b) => Convert.ToHexStringLower(b.Units.SelectMany(u => u.Bytes).ToArray());

    /// <summary>Runs every case of a kind and reports how many differ, with the first few.</summary>
    static void All(string kind, Func<JsonElement, (string Expected, string Actual)> run)
    {
        var wrong = new List<string>();
        int n = 0;
        foreach (var c in Golden.Value.GetProperty(kind).EnumerateArray())
        {
            var (expected, actual) = run(c);
            if (expected != actual)
                wrong.Add($"case {n}\n  model {expected}\n  here  {actual}");
            n++;
        }
        Assert.True(n > 100);
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {n} differ\n" + string.Join("\n", wrong.Take(4)));
    }

    [GameDataFact]
    public void ComputerTurns() => All("ai", c =>
    {
        var battle = Load(c);
        foreach (var u in battle.Units)
            u.SpellChance = 0;
        int Index(Unit u) => Array.IndexOf(battle.Units, u);
        var log = new List<string>();
        var actor = battle.Units[c.GetProperty("unit").GetInt32()];
        battle.Cursor.ShowRange(actor);
        foreach (var order in Ai.Act(battle, actor, c.GetProperty("own").GetBoolean(), showsCommandRange: c.GetProperty("light").GetBoolean()))
        {
            switch (order)
            {
                case MoveOrder m:
                    log.Add($"[\"m\",{Index(m.Unit)},{m.Member.Index},{m.To.X},{m.To.Y}]");
                    TurnFlow.Put(m.Member, m.To);
                    break;
                case AttackOrder a:
                    var (mine, his) = Expected(battle, a);
                    log.Add($"[\"a\",{Index(a.Unit)},{a.Member.Index},{Index(a.Target.Unit)},{a.Target.Index},{mine},{his}]");
                    Hurt(a.Target, mine);
                    Hurt(a.Member, his);
                    break;
                case RestOrder r:
                    log.Add($"[\"r\",{Index(r.Unit)}]");
                    r.Unit[0].Set(MemberState.Acted);
                    break;
            }
            battle.Cursor.ShowRange(actor);
        }
        return (c.GetProperty("out").GetRawText().Replace(" ", ""), $"[{string.Join(",", log)}]");
    });

    /// <summary>The model lets every fight end as the computer expects, with the original's mistake about archers.</summary>
    static (int, int) Expected(Battle battle, AttackOrder a)
    {
        var (from, to) = (new Cell(a.Member.X, a.Member.Y), new Cell(a.Target.X, a.Target.Y));
        bool answers = Combat.CanAnswerAsForecast(battle, a.Target, from.Distance(to));
        return (Combat.OddsOf(battle, a.Member, from, a.Target, to, true).Expected,
            Combat.OddsOf(battle, a.Target, to, a.Member, from, answers).Expected);
    }

    static void Hurt(Member m, int damage)
    {
        m.Hp = Math.Max(0, m.Hp - damage);
        if (m.Hp == 0)
            foreach (var x in m.IsCommander ? m.Unit.All : [m])
                x.Set(MemberState.Fallen);
    }

    static string Text(Casting? c) => c is { } x ? $"[{x.Spell},{x.At.X},{x.At.Y}]" : "null";

    [GameDataFact]
    public void ChoiceOfSpells() => All("choose", c =>
    {
        var battle = Load(c);
        // the model also gives the sum of effects, second in its list
        var expected = c.GetProperty("out").EnumerateArray()
            .Select(x => x.ValueKind == JsonValueKind.Null ? "null" : $"[{x[0]},{x[2]},{x[3]}]");
        Ai.MarkEscorted(battle);
        var actual = battle.Units.Take(10).Select(u => u.Mp == 0 ? "null" : Text(Spells.Choose(battle, u)));
        return (string.Join(" ", expected), string.Join(" ", actual));
    });

    [GameDataFact]
    public void ChoiceOfHealing() => All("heal", c =>
    {
        var battle = Load(c);
        return (c.GetProperty("out").GetRawText().Replace(" ", ""),
            $"[{string.Join(",", battle.Units.Take(10).Select(u => Text(Spells.ChooseHealing(battle, u))))}]");
    });

    [GameDataFact]
    public void EffectsOfSpells() => All("cast", c =>
    {
        var battle = Load(c);
        int Get(string name) => c.GetProperty(name).GetInt32();
        var caster = battle.Units[Get("unit")][Get("member")];
        Spells.Cast(battle, Get("spell"), caster, new Cell(Get("x"), Get("y")), c.GetProperty("player").GetBoolean());
        string heroes = string.Concat(Enumerable.Range(1, 19).Select(n => Convert.ToHexStringLower(battle.Save.Hero(n).Bytes)));
        return ($"spell {Get("spell")} {c.GetProperty("rng")} {c.GetProperty("out").GetString()} {c.GetProperty("tiles").GetString()} {c.GetProperty("heroes").GetString()![80..]}",
            $"spell {Get("spell")} {battle.Rng.Value} {Raw(battle)} {Convert.ToHexStringLower(battle.Ground.Tile)} {heroes}");
    });

    [GameDataFact]
    public void StartOfAPhase() => All("start", c =>
    {
        var battle = Load(c);
        Turns.Start(battle, c.GetProperty("sides").GetInt32());
        return ($"{c.GetProperty("rng")} {c.GetProperty("out").GetString()}", $"{battle.Rng.Value} {Raw(battle)}");
    });

    [GameDataFact]
    public void CellsForTeleportAndAttack() => All("cells", c =>
    {
        var battle = Load(c);
        var u = battle.Units[c.GetProperty("unit").GetInt32()];
        var m = u[c.GetProperty("member").GetInt32()];
        static string List(IEnumerable<Cell> cells) => "[" + string.Join(",", cells.OrderBy(x => x.X).ThenBy(x => x.Y).Select(x => $"[{x.X},{x.Y}]")) + "]";
        return (c.GetProperty("teleport").GetRawText().Replace(" ", "") + c.GetProperty("attack").GetRawText().Replace(" ", ""),
            List(Spells.TeleportCells(battle, u[0], battle.Units[c.GetProperty("sent").GetInt32()]))
            + List(Combat.Targets(battle, m, new Cell(m.X, m.Y)).Select(t => new Cell(t.X, t.Y))));
    });
}
