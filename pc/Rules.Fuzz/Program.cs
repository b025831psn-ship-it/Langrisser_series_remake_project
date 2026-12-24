using System.Collections.Concurrent;
using System.Diagnostics;
using Langrisser.Rules;
using Langrisser.Rules.Fuzz;

// Plays scenario 1 over and over without a screen, with every legal order in senseless sequences, and reports what is broken.
// Rules.Fuzz GAMES [FIRST_SEED] : every seed is one game and always the same one.
// Rules.Fuzz -s FILE : writes a saved game as it is after scenario 1.
// Rules.Fuzz -v SEED : that game with everything that happens. Add --wild for heroes who know every spell and monster.
bool wild = args.Contains("--wild");
args = [.. args.Where(a => a != "--wild")];
string data = Path.Combine(Find(AppContext.BaseDirectory), "data", "original");
var world = new World(GameTables.Load(data), ScenarioFile.Load(data, 1), ScenarioFile.Load(data, ScenarioFile.Questions));
if (args is ["-v", var one])
{
    var g = new RandomGame(world, int.Parse(one), wild) { Log = Console.WriteLine };
    g.Play();
    Console.WriteLine(g.End);
    foreach (var p in g.Problems)
        Console.WriteLine($"PROBLEM {p}");
    return;
}
if (args is ["-s", var target])            // what the game writes after a won scenario 1
{
    var save = ScenarioStart.NewGame(world.Tables);
    save.Scenario = 2;
    File.WriteAllBytes(target, SavedGame.Of(save, DateTime.Now).Write());
    return;
}
int games = args.Length > 0 ? int.Parse(args[0]) : 1000, first = args.Length > 1 ? int.Parse(args[1]) : 1;
var ends = new ConcurrentDictionary<string, int>();
var found = new ConcurrentDictionary<string, ConcurrentBag<(int Seed, string Text)>>();
var fired = new ConcurrentDictionary<string, int>();
var foreseen = new ConcurrentBag<(Outlook Foreseen, int Attacker, int Defender)>();
long steps = 0;
var watch = Stopwatch.StartNew();
Parallel.For(first, first + games, seed =>
{
    var g = new RandomGame(world, seed, wild);
    g.Play();
    foreach (var f in g.Foreseen)
        if (f.Left is var (a, d))
            foreseen.Add((f.Foreseen, a, d));
    ends.AddOrUpdate(g.End, 1, (_, n) => n + 1);
    Interlocked.Add(ref steps, g.Steps);
    foreach (var f in g.Fired)
        fired.AddOrUpdate(f, 1, (_, n) => n + 1);
    if (g.End.StartsWith("goes on"))
        found.GetOrAdd("no end", _ => []).Add((seed, g.Standing));
    foreach (var p in g.Problems.DistinctBy(p => p.Kind))
        found.GetOrAdd(p.Kind, _ => []).Add((seed, p.Text));
});
Console.WriteLine($"{games} games, {steps} orders, {watch.Elapsed.TotalSeconds:F0} s");
foreach (var e in ends.OrderByDescending(e => e.Value))
    Console.WriteLine($"  {e.Value,6} {e.Key}");
Console.WriteLine($"event scripts that ran: {fired.Count} of {world.Scenario.Events.Conditions.Count}");
foreach (var c in world.Scenario.Events.Conditions.Select(RandomGame.NameOf).Where(n => !fired.ContainsKey(n)))
    Console.WriteLine($"  never: {c}");
if (!foreseen.IsEmpty)
{
    Console.WriteLine($"{foreseen.Count} fights foreseen: HP left {foreseen.Average(f => f.Foreseen.Attacker.Hp):F2} and {foreseen.Average(f => f.Foreseen.Defender.Hp):F2}, came {foreseen.Average(f => f.Attacker):F2} and {foreseen.Average(f => f.Defender):F2}");
    foreach (var g in foreseen.GroupBy(f => (f.Foreseen.Defender.Falls + 9) / 10 * 10).OrderBy(g => g.Key))
        Console.WriteLine($"  defender falls, foreseen up to {g.Key,3}%: came in {100.0 * g.Count(f => f.Defender == 0) / g.Count():F0}% of {g.Count()}");
}
foreach (var (kind, list) in found.OrderByDescending(f => f.Value.Count))
{
    Console.WriteLine($"PROBLEM {kind}: in {list.Count} games");
    foreach (var (seed, text) in list.OrderBy(l => l.Seed).Take(4))
        Console.WriteLine($"    seed {seed}: {text}");
}

static string Find(string from)
{
    for (var d = new DirectoryInfo(from); d != null; d = d.Parent)
        if (File.Exists(Path.Combine(d.FullName, "data", "original", "scenario001.bin")))
            return d.FullName;
    throw new DirectoryNotFoundException("pc/data/original is missing (tools/pcdata.py makes it)");
}
