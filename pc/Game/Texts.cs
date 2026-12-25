using System.Text;
using System.Text.RegularExpressions;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The Korean translation (data/text): one CSV per scenario and one for names, classes, items and messages.</summary>
public sealed partial class Texts
{
    const int FirstClass = 226, FirstSpell = 16, FirstTroop = 103, FirstAbout = 37;     // places in their blocks
    /// <summary>Langrisser I has other messages at 90 and 91.</summary>
    int FirstMonster => _tables.IsFirst ? 43 : 90;

    readonly Dictionary<(string Block, int Index), string> _common, _scenario;
    readonly GameTables _tables;

    public Texts(GameTables tables, int scenario)
    {
        _tables = tables;
        _common = Read(Assets.File("text/common.csv"), "ko");
        // the words after the opening questions lie in the questions' file, in the place of the victory conditions
        var (questions, afterThem) = (tables.Edition.Questions, tables.Edition.AfterQuestions);
        bool after = scenario == afterThem;
        // scenes without words (104, 106, 107) have no file
        var file = Assets.File($"text/scenario{(after ? questions : scenario):D2}.csv");
        _scenario = scenario <= afterThem || File.Exists(file) ? Read(file, "ko") : [];
        // and so do the words of the scenes after the last chapter, whose own block of talk is empty (ScenarioFile.Text)
        if (after || scenario > afterThem && !_scenario.Keys.Any(k => k.Block == "dialogue"))
        {
            foreach (var own in _scenario.Keys.Where(k => k.Block == "dialogue").ToList())
                _scenario.Remove(own);
            foreach (var (key, text) in _scenario.Where(l => l.Key.Block == "objectives").ToList())
                _scenario[("dialogue", key.Index)] = text;
        }
    }

    /// <summary>What became of everybody. Langrisser I keeps it with the last lines of its scenario 18.</summary>
    public static Texts Epilogue(GameTables tables)
    {
        const int second = 102, first = 18;
        if (!tables.IsFirst)
            return new(tables, second);
        var texts = new Texts(tables, first);
        foreach (var (key, text) in Read(Assets.File("text/epilogue.csv"), "ko"))
            texts._scenario[("briefing", key.Item2)] = text;
        return texts;
    }

    public string System(int n) => _common.GetValueOrDefault(("system", n), "");
    /// <summary>The letters at the end tell apart classes of the same name; the game does not show them (its own names are at 0x06072674).</summary>
    public string Class(int n) =>
        Traces.Stretched("class", _common.GetValueOrDefault(("sound_test_and_classes", FirstClass + n), $"병종 {n}").TrimEnd([.. "ABCDEFGHIJKLMNOPQRSTUVWXYZ"]));
    public string Item(int n) => n > Trade.LastItem ? Thing(n) : Traces.Stretched("item", Thing(n));
    string Thing(int n) => _common.GetValueOrDefault(("items", n - 1), $"물건 {n}");
    /// <summary>Three lines: what a thing is and what it does.</summary>
    public string About(int item) =>
        string.Join("\n", Enumerable.Range(FirstAbout + 3 * (item - 1), 3).Select(n => _common.GetValueOrDefault(("items", n), "")).Where(l => l != ""));
    public string Spell(int n) => Traces.Stretched("spell", System(FirstSpell + n));
    public string Monster(int n) => Traces.Stretched("spell", System(FirstMonster + n));
    /// <summary>By the bit of a commander's knowledge: a spell, or behind them all a monster to call.</summary>
    public string Learned(int bit) => bit < _tables.Edition.SpellCount ? Spell(bit) : Monster(bit - _tables.Edition.SpellCount);
    public string Troop(int type) => Traces.Stretched("troop", System(FirstTroop + type));
    public string Title(int scenario) => Traces.Stretched("title", _common.GetValueOrDefault(("scenario_titles", scenario - 1), ""));
    /// <summary>Name of a unit by its number, 0 for the narrator.</summary>
    public string Name(int unit) => unit == 0 ? "" : Traces.Stretched("name", _common.GetValueOrDefault(("names", ScenarioFile.NameLine(_tables, unit) - 1), ""));
    /// <summary>The hidden scenarios 71 to 73 have the numbers 22 to 24 and are called X1 to X3 (0x0603BF64, 0x0601DED0, 0x0601EB7C).</summary>
    public static string Chapter(int number) => number > GameTables.LastChapter ? $"X{number - GameTables.LastChapter}" : $"{number}";
    public string Hero => Name(1);

    /// <summary>A line of the scenario, its pages separately. Lines count from 1.</summary>
    public string[] Pages(string block, int line, params string[] values) =>
        [.. Fill(_scenario.GetValueOrDefault((block, line - 1), ""), values).Split("[page]")
            .Select(p => p.Replace("[wait]", "").Trim('\n')).Where(p => p.Trim() != "")];

    /// <summary>A line of the story window (0x06027B50); its number is that of the turns played so far.</summary>
    public string Told(int line, int turns) => string.Join("\n", Pages("objectives", line, $"{turns}"));

    public string Line(string block, int line) => string.Join("\n", Pages(block, line));

    /// <summary>Puts names or numbers into a message, one after the other, and picks the particles that fit them.</summary>
    public static string Fill(string text, params string[] values)
    {
        int i = 0;
        string last = "";
        return Code().Replace(text, m =>
        {
            switch (m.Value)
            {
                case "[br]": return "\n";
                case "[wait]" or "[page]": return m.Value;
                case "[name]" or "[num]":
                    last = i < values.Length ? values[i++] : Assets.IsFirst ? "레딘" : "엘윈";
                    return last;
                default:
                    var (closed, open) = m.Value.Trim('[', ']').Split('/') is [var a, var b] ? (a, b) : (m.Value, m.Value);
                    return Particle(last, closed, open);
            }
        });
    }

    /// <summary>The first form follows a syllable with a final consonant, the second one without; 으로 also not after ㄹ.</summary>
    public static string Particle(string word, string closed, string open)
    {
        char c = word.LastOrDefault(ch => ch is >= '가' and <= '힣' or >= '0' and <= '9');
        int final = c is >= '가' ? (c - '가') % 28 : c is '0' or '1' or '3' or '6' or '7' or '8' ? 1 : 0;
        return final == 0 || closed == "으로" && final == 8 ? open : closed;
    }

    [GeneratedRegex(@"\[[^\]]+\]")]
    private static partial Regex Code();

    static Dictionary<(string, int), string> Read(string file, string column)
    {
        var rows = Rows(File.ReadAllText(file, Encoding.UTF8)).ToList();
        int block = rows[0].IndexOf("block"), index = rows[0].IndexOf("index"), text = rows[0].IndexOf(column);
        return rows.Skip(1).Where(r => r.Count > text).ToDictionary(r => (r[block], int.Parse(r[index])), r => Points().Replace(r[text], "· ").Replace('・', '·'));
    }

    /// <summary>What is said in a movie, in Korean, with the seconds from and to which it is shown (text/movies.csv).</summary>
    public static (double From, double To, string Text)[] Spoken(int movie)
    {
        if (!Assets.Exists("text/movies.csv"))
            return [];
        var rows = Rows(File.ReadAllText(Assets.File("text/movies.csv"), Encoding.UTF8)).ToList();
        int number = rows[0].IndexOf("movie"), from = rows[0].IndexOf("start"), to = rows[0].IndexOf("end"), text = rows[0].IndexOf("ko");
        return [.. rows.Skip(1).Where(r => r.Count > text && r[text] != "" && int.Parse(r[number]) == movie)
            .Select(r => (Seconds(r[from]), Seconds(r[to]), r[text].Replace("[br]", "\n")))];

        static double Seconds(string s) => double.Parse(s, global::System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The Japanese point is not in the font; at the beginning of a line it stands before an item of a list.</summary>
    [GeneratedRegex(@"(?<=^|\n|\]|\s)・")]
    private static partial Regex Points();

    static IEnumerable<List<string>> Rows(string csv)
    {
        var (row, field, quoted) = (new List<string>(), new StringBuilder(), false);
        csv = csv.TrimStart('\uFEFF');
        for (int i = 0; i < csv.Length; i++)
        {
            char c = csv[i];
            if (quoted)
            {
                if (c != '"')
                    field.Append(c);
                else if (i + 1 < csv.Length && csv[i + 1] == '"')
                    field.Append(csv[i++]);
                else
                    quoted = false;
            }
            else if (c == '"')
                quoted = true;
            else if (c is ',' or '\n')
            {
                row.Add(field.ToString());
                field.Clear();
                if (c != '\n')
                    continue;
                yield return row;
                row = [];
            }
            else if (c != '\r')
                field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0)
            yield return [.. row, field.ToString()];
    }
}
