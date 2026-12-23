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
    public const int Automatic = 0, InBattle = 1, FirstBetween = 2, Count = 5;

    static string Folder { get; } = Path.Combine(OS.GetUserDataDir(), "saves");
    static string FileOf(int place) => Path.Combine(Folder, $"{place}.sav");

    public static SavedGame? Read(int place)
    {
        try
        {
            return File.Exists(FileOf(place)) ? SavedGame.Read(File.ReadAllBytes(FileOf(place))) : null;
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

    // ------------------------------------------------------------ windows

    static string NameOf(int place) => place switch
    {
        Automatic => "자동 저장",
        InBattle => "전투 중",
        _ => $"{place - FirstBetween + 1}번",
    };

    static Choice Line(int place, SavedGame? game, Texts texts, GameTables tables, bool toLoad)
    {
        if (game == null)
            return new Choice($"{NameOf(place)}   비어 있음", !toLoad);
        int n = game.Save.Scenario;
        string turn = game.Battle != null ? $" {game.Save.Turn}턴" : " 준비";
        return new Choice($"{NameOf(place)}   {tables.Chapter(n)}장 「{texts.Title(n)}」{turn}", true, $"{game.Time:M월 d일 HH:mm}");
    }

    /// <summary>Null: nothing chosen.</summary>
    public static async Task<SavedGame?> AskLoad(Windows windows, Texts texts, GameTables tables)
    {
        var games = Enumerable.Range(0, Count).Select(Read).ToList();
        int at = Math.Max(0, games.IndexOf(games.Where(g => g != null).MaxBy(g => g!.Time)));
        int answer = await windows.Ask("불러오기", [.. games.Select((g, p) => Line(p, g, texts, tables, toLoad: true)), new Choice("돌아가기")], start: at);
        return answer >= 0 && answer < Count ? games[answer] : null;
    }

    /// <summary>Between scenarios: into one of the three places, or not at all.</summary>
    public static async Task AskSave(Windows windows, SaveData save, Texts texts, GameTables tables)
    {
        while (true)
        {
            var places = Enumerable.Range(FirstBetween, Count - FirstBetween).ToList();
            int answer = await windows.Ask("진행 상황을 저장하시겠습니까?",
                [.. places.Select(p => Line(p, Read(p), texts, tables, toLoad: false)), new Choice("저장하지 않기")]);
            if (answer < 0 || answer >= places.Count)
                return;
            if (Read(places[answer]) != null && await windows.Ask($"{NameOf(places[answer])}에 있던 것을 지우고 저장할까요?", "저장", "돌아가기") != 0)
                continue;
            if (await Report(windows, Write(places[answer], SavedGame.Of(save, DateTime.Now))))
                return;
        }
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
public sealed record Settings(bool FightScenes = true, int Volume = 100, bool Rich = true)
{
    static string PathOf { get; } = Path.Combine(OS.GetUserDataDir(), "settings.json");

    public static Settings Load()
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

    public void Save()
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
