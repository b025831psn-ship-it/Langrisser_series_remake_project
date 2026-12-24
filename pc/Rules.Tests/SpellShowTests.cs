using System.IO.Compression;
using System.Text.Json;

namespace Langrisser.Rules.Tests;

/// <summary>The pictures and sounds of spells against tools/golden_spells.py, which records them from the original's own code.</summary>
public class SpellShowTests
{
    static string Line(int white, IEnumerable<int> sounds, IEnumerable<string> pieces) =>
        $"white {white}, sounds {string.Join(' ', sounds)}, {string.Join(' ', pieces)}";

    static string Line(JsonElement p) => Line(p[0].GetInt32(), p[1].EnumerateArray().Select(s => s.GetInt32()).Where(s => s != StopSound),
        p[2].EnumerateArray().Select(s => s.GetRawText()));

    /// <summary>Stops an effect of the menu, nothing of the spell.</summary>
    const int StopSound = 26;

    static string Line(SpellPicture p) => Line(p.White, p.Sounds,
        p.Pieces.Select(s => $"[{s.X},{s.Y},{s.Width},{s.Height},{s.Tile},{(s.FlipX ? 1 : 0) + (s.FlipY ? 2 : 0)},{s.Grow}]"));

    /// <summary>
    /// The original marks a light that has gone with -1 for its place, so the lights behind the first one of the magic
    /// arrow vanish when that one happens to be one dot left of the Saturn's screen. The PC version has no such edge.
    /// The recordings show the map from column 4 on; a picture of a light starts 8 dots left of its place.
    /// </summary>
    const int LostAt = 4 * 24 - 1 - 8;

    /// <summary>What one list's picture has and the other's has not.</summary>
    static string Only(List<string> a, List<string> b, int i) =>
        string.Join(' ', (a.ElementAtOrDefault(i) ?? "").Split(' ').Except((b.ElementAtOrDefault(i) ?? "").Split(' ')));

    [GameDataFact]
    public void EveryPictureIsTheOriginals()
    {
        using var zip = new GZipStream(File.OpenRead(GameData.SpellCases), CompressionMode.Decompress);
        var wrong = new List<string>();
        int n = 0, pictures = 0, lost = 0;
        foreach (var c in JsonDocument.Parse(zip).RootElement.GetProperty("map").EnumerateArray())
        {
            n++;
            var raw = Convert.FromHexString(c.GetProperty("units").GetString()!);
            var units = Enumerable.Range(0, 20).Select(i => new Unit(raw.AsSpan(104 * i, 104))).ToArray();
            var battle = new Battle(GameData.Tables, new SaveData(), units, GameData.Scenario(1).Map().NewGround(), new Rng());
            var target = c.GetProperty("target");
            int spell = c.GetProperty("spell").GetInt32();
            var show = new SpellShow(battle, spell, units[0][0], new Cell(target[0].GetInt32(), target[1].GetInt32()), new Rng(c.GetProperty("seed").GetInt32()));
            var expected = c.GetProperty("pictures").EnumerateArray().Select(Line).ToList();
            var actual = show.Play().Select(Line).ToList();
            pictures += expected.Count;
            const string empty = "white 0, sounds , ";
            while (actual.Count > expected.Count && actual[^1] == empty)
                actual.RemoveAt(actual.Count - 1);
            int same = expected.Zip(actual).TakeWhile(p => p.First == p.Second).Count();
            if (spell == 0 && same < expected.Count && expected.Count == actual.Count && Only(expected, actual, same) == "" && actual[same].Contains($"[{LostAt},"))
            {
                lost++;
                continue;
            }
            if (same < expected.Count || same < actual.Count)
                wrong.Add($"case {n}, spell {spell}: {expected.Count} pictures, here {actual.Count}; first different {same}\n"
                    + $"  original {Only(expected, actual, same)}\n  here     {Only(actual, expected, same)}");
        }
        Assert.True(n > 100 && pictures > 10000 && lost < n / 40);
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {n} differ\n" + string.Join("\n", wrong.Take(8)));
    }

    static string Scene(int x, int y, int motion, int white, IEnumerable<int> tint, IEnumerable<int> sounds, IEnumerable<string> pieces, IEnumerable<string> bolts) =>
        $"at {x},{y} motion {motion} tint {string.Join(',', tint)} {Line(white, sounds, pieces)} bolts {string.Join(' ', bolts)}";

    static string Scene(JsonElement p) => Scene(p[0].GetInt32(), p[1].GetInt32(), p[2].GetInt32(), p[3].GetInt32(), p[4].EnumerateArray().Select(v => v.GetInt32()),
        p[5].EnumerateArray().Select(v => v.GetInt32()), p[6].EnumerateArray().Select(v => v.GetRawText()), p[7].EnumerateArray().Select(v => v.GetRawText()));

    [GameDataFact]
    public void EverySceneIsTheOriginals()
    {
        using var zip = new GZipStream(File.OpenRead(GameData.SpellCases), CompressionMode.Decompress);
        var wrong = new List<string>();
        int n = 0;
        foreach (var c in JsonDocument.Parse(zip).RootElement.GetProperty("stage").EnumerateArray())
        {
            var units = Enumerable.Range(0, 20).Select(_ => new Unit(new byte[104])).ToArray();
            units[0] = new Unit(Convert.FromHexString(c.GetProperty("unit").GetString()!));
            var ground = GameData.Scenario(1).Map().NewGround();
            var caster = units[0][0];
            ground.Terrain[ground.Index(new Cell(caster.X, caster.Y))] = c.GetProperty("terrain").GetByte();
            var battle = new Battle(GameData.Tables, new SaveData(), units, ground, new Rng());
            int spell = c.GetProperty("spell").GetInt32();
            int motion = (int)Motion.Stand;
            var actual = new SpellScene(battle, spell, caster, new Rng(c.GetProperty("seed").GetInt32())).Play().Select(p => Scene(p.X, p.Y,
                motion = (int?)p.Motion ?? motion, p.Spell.White, [p.Spell.Tint.R, p.Spell.Tint.G, p.Spell.Tint.B], p.Spell.Sounds,
                p.Spell.Pieces.Select(s => $"[{s.X},{s.Y},{s.Width},{s.Height},{s.Tile},{(s.FlipX ? 1 : 0) + (s.FlipY ? 2 : 0)},{s.Grow}]"),
                p.Bolts.Select(b => $"[{b.X},{b.Y},{b.Part}]"))).ToList();
            var expected = c.GetProperty("pictures").EnumerateArray().Select(Scene).ToList();
            int same = expected.Zip(actual).TakeWhile(p => p.First == p.Second).Count();
            if (same < expected.Count || same < actual.Count)
                wrong.Add($"case {n}, spell {spell}, class {caster.Class}, terrain {c.GetProperty("terrain")}: {expected.Count} pictures, here {actual.Count}; first different {same}\n"
                    + $"  original {Only(expected, actual, same)}\n  here     {Only(actual, expected, same)}");
            n++;
        }
        Assert.True(n >= 64);
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {n} differ\n" + string.Join("\n", wrong.Take(12)));
    }
}
