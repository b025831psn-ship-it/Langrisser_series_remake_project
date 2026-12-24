using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// For comparing the times with the original's: writes down at which picture of the screen something begins and ends. Run
/// with `--fixed-fps 60`, so that a frame is a picture. docs/TIMING.md has the original's side.
/// </summary>
static class Timeline
{
    static StreamWriter? _to;
    static ulong _from;
    static int _depth;

    public static bool Runs => _to != null;
    /// <summary>Seconds, counted in pictures.</summary>
    public static double Now => Engine.GetProcessFrames() / 60.0;

    public static void Begin(string file)
    {
        (_to, _from) = (new StreamWriter(file) { AutoFlush = true }, Engine.GetProcessFrames());
        var begun = new Dictionary<Show, ulong>(ReferenceEqualityComparer.Instance);
        Director.Watched = (_, show, over) =>
        {
            if (!over)
            {
                begun[show] = Engine.GetProcessFrames();
                Note(show.GetType().Name);
                _depth++;
            }
            else
            {
                _depth = Math.Max(0, _depth - 1);
                Note($"= {show.GetType().Name} {Engine.GetProcessFrames() - begun.GetValueOrDefault(show)}");
            }
            return Task.CompletedTask;
        };
    }

    public static void Note(string what) => _to?.WriteLine($"{Engine.GetProcessFrames() - _from,6} {new string(' ', 2 * Math.Max(0, _depth))}{what}");
}
