using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Music, effects and voices, by the original's numbers. Files that are not there are silently left out.</summary>
public partial class Sounds : Node
{
    // effects, as named in the original's test menu
    public const int Opened = 0, Choose = 1, Decide = 2, Cancel = 3, PutOn = 4, TakenOff = 5, Mistake = 6, Fallen = 11, Blade = 12, Arrow = 13, Shout = 17, Counted = 33, Appearing = 46;
    // pieces of music that belong to no scenario
    public const int MusicSettled = 0, MusicPreparation = 21, MusicStory = 22, MusicCleared = 31, MusicResult = 26, MusicTitle = 33;
    const int NoVoice = 65535, MostEffects = 10;

    sealed record Tune(string File, bool Loop, [property: JsonPropertyName("loop_offset")] double? LoopOffset);
    sealed record Table(Dictionary<string, Tune> Music, [property: JsonPropertyName("scream_of_class_type")] int[] ScreamOfClassType,
        [property: JsonPropertyName("restore_voice")] Dictionary<string, int[]> RestoreVoice, Notes Notes);
    sealed record Notes([property: JsonPropertyName("music_volume_while_voice_db")] float MusicWhileVoice);

    static Sounds? _here;

    readonly Table? _table;
    readonly AudioStreamPlayer _music = new(), _voice = new();
    readonly AudioStreamPlayer[] _effects = [.. Enumerable.Range(0, MostEffects).Select(_ => new AudioStreamPlayer())];
    readonly Dictionary<string, AudioStream> _known = [];
    int _playing = -1;
    /// <summary>0x0601660C: from the first voice of an event to its end, or to the next piece, the music is lower.</summary>
    bool _lower;
    /// <summary>The music is dying away.</summary>
    bool _ending;

    public Sounds()
    {
        if (File.Exists(Assets.File("audio/audio.json")))
            _table = JsonSerializer.Deserialize<Table>(File.ReadAllText(Assets.File("audio/audio.json")),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    public override void _Ready()
    {
        _here = this;
        foreach (var player in _effects.Append(_music).Append(_voice))
            AddChild(player);
    }

    public override void _Process(double delta)
    {
        if (_table == null)
            return;
        if (_ending)
        {
            _music.VolumeDb -= (float)delta * 30;
            if (_music.VolumeDb < -50)
                Music(-1);
            return;
        }
        float goal = _lower ? _table.Notes.MusicWhileVoice : 0;
        _music.VolumeDb = Mathf.MoveToward(_music.VolumeDb, goal, (float)delta * 40);
    }

    /// <summary>0 to 100.</summary>
    public static int Volume
    {
        get;
        set
        {
            field = value;
            AudioServer.SetBusMute(0, value == 0);
            AudioServer.SetBusVolumeLinear(0, value / 100f);
        }
    } = 100;

    /// <summary>
    /// 17 recorded voices never play in the original, because their lines lack the command. The user wants to hear them
    /// (2026-12-23); false gives the original's silence.
    /// </summary>
    public static bool Restored { get; set; } = true;

    /// <summary>The voices for the pages of a line; both count lines from 1.</summary>
    public static IReadOnlyList<int> VoicesOf(int scenario, int text, IReadOnlyList<int> given) =>
        Restored && given.All(v => v == NoVoice) && _here?._table?.RestoreVoice.GetValueOrDefault($"{scenario}:{text}") is { } found ? found : given;

    /// <summary>The same piece goes on where it is.</summary>
    public static void Music(int number)
    {
        if (_here is not { _table: { } table } here || here._playing == number && !here._ending)
            return;
        (here._playing, here._lower, here._ending) = (number, false, false);
        here._music.VolumeDb = 0;
        here._music.Stop();
        if (!table.Music.TryGetValue(number.ToString(), out var tune) || here.Load(tune.File) is not { } stream)
            return;
        if (stream is AudioStreamOggVorbis ogg)
            (ogg.Loop, ogg.LoopOffset) = (tune.Loop, tune.LoopOffset ?? 0);
        here._music.Stream = stream;
        here._music.Play();
    }

    /// <summary>The piece dies away.</summary>
    public static void EndMusic()
    {
        if (_here != null)
            _here._ending = _here._playing >= 0;
    }

    /// <summary>Whether a piece without repetition is still heard.</summary>
    public static bool MusicSounds => _here is { _music.Playing: true };

    /// <summary>An event is over: the music is as loud as before.</summary>
    public static void Louder()
    {
        if (_here != null)
            _here._lower = false;
    }

    /// <summary>What still sounds of the effects is cut off, as the original does after a fight or a spell.</summary>
    public static void Silence()
    {
        foreach (var player in _here?._effects ?? [])
            player.Stop();
    }

    public static void Effect(int number) => Play($"sfx/se_{number:D2}.wav");

    static void Play(string file)
    {
        if (Pace.Automatic || _here is not { _table: not null } here || here.Load(file) is not { } stream)
            return;
        // the same effect starts anew instead of sounding twice
        var free = here._effects.FirstOrDefault(e => e.Playing && e.Stream == stream) ?? here._effects.FirstOrDefault(e => !e.Playing);
        if (free == null)
            return;
        free.Stream = stream;
        free.Play();
    }

    /// <summary>The cry of who falls: commanders with a voice of their own, everybody else by the class (0x06073600).</summary>
    public static void Scream(Member m, GameTables tables)
    {
        const int byteOfVoice = 17, second = 200, voices = 20, none = 19;
        if (_here?._table is not { } table)
            return;
        int id = !m.IsCommander ? 0 : m.Unit.Id >= second ? m.Unit.Id - second : m.Unit.Id;
        int type = tables.Class(m.Class, byteOfVoice);
        int number = id is >= 1 and <= voices && id != none ? id - 1 : type < table.ScreamOfClassType.Length ? table.ScreamOfClassType[type] : -1;
        if (number >= 0)
            Play($"sfx/scream_{number:D2}.wav");
    }

    public static bool Speaking => _here?._voice.Playing ?? false;

    public static void Voice(int number)
    {
        if (_here is not { } here)
            return;
        here._voice.Stop();
        if (number == NoVoice || Pace.Skipping || here.Load($"voice/v{number:D4}.ogg") is not { } stream)
            return;
        here._voice.Stream = stream;
        here._voice.Play();
        here._lower = true;
    }

    public static void Hush() => _here?._voice.Stop();

    AudioStream? Load(string file)
    {
        if (_known.TryGetValue(file, out var known))
            return known;
        var path = Assets.File($"audio/{file}");
        if (!File.Exists(path))
            return null;
        AudioStream stream = file.EndsWith(".ogg") ? AudioStreamOggVorbis.LoadFromFile(path) : AudioStreamWav.LoadFromFile(path);
        return file.StartsWith("voice") ? stream : _known[file] = stream;
    }
}
