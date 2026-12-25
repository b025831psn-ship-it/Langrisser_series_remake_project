using System.Text.Json;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// The saved games, a file each in the player's own folder. As in the original one place is for the middle of a battle and
/// three are for the time between scenarios; the turn's beginning is kept by itself as well.
/// </summary>
public static class Saves
{
    public const int Automatic = 0, InBattle = 1, FirstBetween = 2, Between = 3, Count = FirstBetween + Between;

    /// <summary>Each game has its own places, as on the Saturn.</summary>
    static string Folder => Path.Combine(OS.GetUserDataDir(), Assets.IsFirst ? "saves1" : "saves");
    static string FileOf(int place) => Path.Combine(Folder, $"{place}.sav");

    public static SavedGame? Read(int place)
    {
        try
        {
            return File.Exists(FileOf(place)) ? SavedGame.Read(File.ReadAllBytes(FileOf(place))) is { } g && g.Game == Assets.Edition.Number ? g : null : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static bool Any => Enumerable.Range(0, Count).Any(p => Read(p) != null);

    /// <summary>False if it could not be written. The old file stays until the new one is complete.</summary>
    public static bool Write(int place, SavedGame game)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string fresh = FileOf(place) + ".new";
            File.WriteAllBytes(fresh, game.Write());
            File.Move(fresh, FileOf(place), overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PrintErr(e.Message);
            return false;
        }
    }

    // ------------------------------------------------------------ what a line says

    /// <summary>0x0603D250: "1장 『서장』", and for a game saved in battle that it goes on; piece by piece with their colours.</summary>
    public static IEnumerable<(string Text, Color Colour)> Describe(int place, SavedGame? game, Texts texts, GameTables tables)
    {
        if (game == null)
            return [(place == Automatic ? "자동 저장이 없습니다" : "데이터가 없습니다", Colors.White)];
        int n = game.Save.Scenario;
        bool playable = Main.Playable(n);
        Color plain = playable ? Colors.White : Skin.Grey, name = playable ? Skin.Yellow : Skin.Grey;
        string more = place == InBattle ? " 이어서" : place == Automatic ? $" {game.Save.Turn}턴 자동" : "";
        return [($"{Texts.Chapter(tables.Chapter(n))}장 ", plain), ($"『{texts.Title(n)}』", name), (more, plain)];
    }

    /// <summary>Tells how it went and passes it on.</summary>
    public static async Task<bool> Report(Windows windows, bool done)
    {
        await windows.Tell(done ? "저장했습니다." : "저장하지 못했습니다.\n디스크에 빈자리가 있는지 확인해 주십시오.",
            done ? WindowColour.Player : WindowColour.Enemy, seconds: done ? 1 : 0);
        return done;
    }
}

/// <summary>What the player has set in the menu; it lasts from one start of the game to the next.</summary>
/// <param name="FastWalk">The original's game speed, 0x0609C96C.</param>
/// <param name="FastText">0x0609C97C: lines appear whole.</param>
/// <param name="Voices">0x0609C980: people's lines are spoken.</param>
/// <param name="FastFights">0x0609C978: without cries, which the original had to load.</param>
public sealed record Settings(bool FightScenes = true, int Volume = 100, bool Rich = true, bool FastWalk = true, bool FastText = false,
    bool Voices = true, bool FastFights = false)
{
    public SoundChoice Sound { get; init; } = new();

    // what the original does not have (the user's wish, 2026-12-24); with all of it off the game is as it was
    /// <summary>How an attack is likely to end is shown before it is ordered.</summary>
    public bool Foresees { get; init; } = true;
    /// <summary>A key shows where enemies can strike.</summary>
    public bool ShowsThreat { get; init; } = true;
    /// <summary>Whoever knows spells can also search the map for hidden places.</summary>
    public bool Searches { get; init; } = true;
    /// <summary>The map moves while the mouse is held against an edge of the screen (the user's wish, 2026-12-25).</summary>
    public bool EdgesMove { get; init; } = true;
    /// <summary>How many times as fast walks, fights and the computer's phases go; one of <see cref="Speeds"/>.</summary>
    public double Speed { get; init; } = 1;
    /// <summary>One and a half is the user's wish (2026-12-25).</summary>
    public static readonly double[] Speeds = [1, 1.5, 2, 4];

    /// <summary>Fights have air, light, shadows and dust (the user's choice, 2026-12-24); else the painted background as it is.</summary>
    public bool FightScenery { get; init; } = true;
    /// <summary>Spells light up the map and throw sparks and smoke (the user's wish, 2026-12-25); else the original's pictures alone.</summary>
    public bool SpellLights { get; init; } = true;
    /// <summary>Blows and shots in fights throw sparks, dust and light (the user's choice, 2026-12-25); needs FightScenery.</summary>
    public bool FightLights { get; init; } = true;
    /// <summary>The camera dives from the map into the fight, after the third game (the user's choice, 2026-12-24); else it only grows dark.</summary>
    public bool Dives { get; init; } = true;

    /// <summary>Time of day, weather, wind and lamps on the map (the user's choice, 2026-12-25); else every map lies in the same sunlight.</summary>
    public bool MapMood { get; init; } = true;

    static Settings? _now;
    public static Settings Now => _now ??= Load();

    /// <summary>Takes effect at once and is kept.</summary>
    public static void Change(Settings to)
    {
        (var before, _now) = (Now, to);
        Sounds.Volume = to.Volume;
        Sounds.Choice = to.Sound;
        if (to.Rich != before.Rich)
            StageView.Rich = to.Rich;
        if (to.MapMood != before.MapMood)
            StageView.MoodChanged();
        to.Save();
    }

    static string PathOf { get; } = Path.Combine(OS.GetUserDataDir(), "settings.json");

    static Settings Load()
    {
        try
        {
            return File.Exists(PathOf) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathOf)) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    void Save()
    {
        try
        {
            File.WriteAllText(PathOf, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PrintErr(e.Message);
        }
    }
}
