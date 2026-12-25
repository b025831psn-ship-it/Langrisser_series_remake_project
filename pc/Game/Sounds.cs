using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Whose recordings are heard: the Saturn's or those of the PC-FX release; spells are called out only by the latter's.</summary>
public sealed record SoundChoice(bool FxMusic = false, bool FxVoices = false, bool SpellCalls = false);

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
        [property: JsonPropertyName("scream_of_unit")] Dictionary<string, int>? ScreamOfUnit,
        [property: JsonPropertyName("restore_voice")] Dictionary<string, int[]>? RestoreVoice, Notes Notes);
    sealed record Notes([property: JsonPropertyName("music_volume_while_voice_db")] float MusicWhileVoice);

    sealed record FxTable(Dictionary<string, Tune> Music);

    const string Fx = "pcfx/";
    /// <summary>
    /// The spell recordings lie by persons, in the order of the original's own sound test (its names 150 to 166); here by the
    /// number of the name of who casts. Lana and the Dark Princess have the voice recorded for Liana and Lana.
    /// </summary>
    static readonly Dictionary<int, int> CallerOf = new()
    {
        [1] = 0, [5] = 1, [9] = 2, [16] = 3, [14] = 4, [15] = 5, [11] = 6, [12] = 7, [17] = 8, [18] = 9, [2] = 10, [3] = 10, [10] = 10, [21] = 10,
        [8] = 11, [7] = 12, [6] = 13, [4] = 14, [20] = 15, [13] = 16,
    };
    /// <summary>By the number of the spell; both strengths of a spell have the same name, and Quick and Again are the other way round.</summary>
    static readonly int[] CallOf = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 9, 10, 10, 11, 12, 13, 13, 14, 14, 15, 16, 17, 18, 20, 19, 21];

    /// <summary>
    /// Pieces of Langrisser II that are much quieter than those of the other side are played louder, in dB. The original plays
    /// all alike; the user wants it so (2026-12-25).
    /// </summary>
    static readonly Dictionary<int, float> Raised = new() { [3] = 3.5f, [11] = 4, [18] = 4 };

    static Sounds? _here;

    Table? _table;
    FxTable? _fx;
    readonly AudioStreamPlayer _music = new(), _voice = new();
    readonly AudioStreamPlayer[] _effects = [.. Enumerable.Range(0, MostEffects).Select(_ => new AudioStreamPlayer())];
    readonly Dictionary<string, AudioStream> _known = [];
    int _playing = -1, _speaks = NoVoice;
    /// <summary>0x0601660C: from the first voice of an event to its end, or to the next piece, the music is lower.</summary>
    bool _lower;
    /// <summary>How loud the piece is when nobody speaks.</summary>
    float Full => Assets.IsFirst ? 0 : Raised.GetValueOrDefault(_playing);
    /// <summary>The music is dying away.</summary>
    bool _ending;
    /// <summary>The piece of the side whose turn begins; it follows when the other side's has died away.</summary>
    int? _after;
    /// <summary>Where the pieces of both sides were left, in seconds.</summary>
    readonly Dictionary<int, float> _places = [];

    public Sounds() => ReadTables();

    /// <summary>The voices of the game that has been chosen.</summary>
    public static void Reload() => _here?.ReadTables();

    void ReadTables()
    {
        _table = Read<Table>("audio/audio.json");
        _fx = Read<FxTable>($"audio/{Fx}audio.json");

        static T? Read<T>(string file) where T : class => !File.Exists(Assets.File(file)) ? null
            : JsonSerializer.Deserialize<T>(File.ReadAllText(Assets.File(file)), new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    /// <summary>Whether the recordings of the PC-FX release are there to choose.</summary>
    public static bool HasFx => _here?._fx != null;
    /// <summary>The voices of that release are those of Langrisser II.</summary>
    public static bool HasFxVoices => HasFx && !Assets.IsFirst;

    /// <summary>What the player has chosen; music that is playing begins anew with the other recording.</summary>
    public static SoundChoice Choice
    {
        get;
        set
        {
            bool other = field.FxMusic != value.FxMusic;
            field = value;
            if (other)
                _here?._places.Clear();         // the other recording has other lengths
            if (!other || _here is not { _playing: >= 0, _ending: false } here)
                return;
            int piece = here._playing;
            here._playing = -1;
            Music(piece);
        }
    } = new();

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
        if (_after is { } next)
        {
            const int outPerSecond = 100, quiet = -40, comesFrom = -20;
            _music.VolumeDb -= (float)delta * outPerSecond;
            if (_music.VolumeDb > quiet)
                return;
            _places[_playing] = _music.GetPlaybackPosition();
            Start(next, _places.GetValueOrDefault(next));
            _music.VolumeDb = comesFrom + Full;
            return;
        }
        float goal = Full + (_lower ? _table.Notes.MusicWhileVoice : 0);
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
        Restored && given.All(v => v == NoVoice) && _here?._table?.RestoreVoice?.GetValueOrDefault($"{scenario}:{text}") is { } found ? found : given;

    /// <summary>
    /// At every change of sides each side's piece goes on where it was left. In the original it begins anew each time (0x060167B0),
    /// so of many pieces only the beginning is ever heard; false gives that.
    /// </summary>
    public static bool GoesOn { get; set; } = true;

    /// <summary>The piece of the side whose turn begins.</summary>
    public static void MusicOfSide(int number)
    {
        if (_here is not { } here)
            return;
        if (here._playing == number && !here._ending)
            here._after = null;
        else if (GoesOn && here is { _playing: >= 0, _ending: false })
            here._after = number;
        else
            Music(number);
    }

    /// <summary>The same piece goes on where it is.</summary>
    public static void Music(int number)
    {
        if (_here is not { } here)
            return;
        if (number is < 0 or MusicTitle or MusicStory or MusicPreparation or MusicCleared)      // no battle, or the end of one
            here._places.Clear();
        if (here._playing == number && !here._ending)
            here._after = null;
        else
            here.Start(number);
    }

    void Start(int number, float from = 0)
    {
        if (_table is not { } table)
            return;
        (_playing, _lower, _ending, _after) = (number, false, false, null);
        Timeline.Note($"music {number}");
        _music.VolumeDb = Full;
        _music.Stop();
        // pieces the PC-FX release lacks are the Saturn's
        string name = number.ToString();
        Tune? tune = null;
        var stream = Choice.FxMusic && _fx?.Music.TryGetValue(name, out tune) == true ? Load(Fx + tune.File) : null;
        if (stream == null && table.Music.TryGetValue(name, out tune))
            stream = Load(tune.File);
        if (stream == null || tune == null)
            return;
        if (stream is AudioStreamOggVorbis ogg)
            (ogg.Loop, ogg.LoopOffset) = (tune.Loop, tune.LoopOffset ?? 0);
        _music.Stream = stream;
        _music.Play(from);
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

    /// <summary>
    /// The cry before a fight: the second side's does not cut off the first one's, so both run together into one long cry. The
    /// original gives each request a free place of its own (0x06016BB4). It does so with its other basic effects too; those
    /// start anew here, because many blows on top of each other become too loud.
    /// </summary>
    public static void Cry() => Play($"sfx/se_{(int)FightSound.Cry:D2}.wav", together: true);

    static void Play(string file, bool together = false)
    {
        Timeline.Note(file);
        if (Pace.Automatic || _here is not { _table: not null } here || here.Load(file) is not { } stream)
            return;
        // the same effect starts anew instead of sounding twice
        var same = together ? null : here._effects.FirstOrDefault(e => e.Playing && e.Stream == stream);
        var free = same ?? here._effects.FirstOrDefault(e => !e.Playing);
        if (free == null)
            return;
        free.Stream = stream;
        free.Play();
    }

    /// <summary>The cry of who falls: commanders with a voice of their own, everybody else by the class (0x06073600).</summary>
    public static void Scream(Member m, GameTables tables)
    {
        const int byteOfVoice = 17, second = 200, voices = 20, none = 19;
        if (_here?._table is not { } table || Settings.Now.FastFights)
            return;
        int id = !m.IsCommander ? 0 : m.Unit.Id >= second ? m.Unit.Id - second : m.Unit.Id;
        int type = tables.Class(m.Class, byteOfVoice);
        int number = table.ScreamOfUnit is { } own ? m.IsCommander && own.TryGetValue($"{id}", out int voice) ? voice : -1
            : id is >= 1 and <= voices && id != none ? id - 1 : -1;
        if (number < 0)
            number = type < table.ScreamOfClassType.Length ? table.ScreamOfClassType[type] : -1;
        if (number >= 0)
            Play($"sfx/scream_{number:D2}.wav");
    }

    /// <summary>0x06013504: these two do not sound to their end.</summary>
    public static bool IsCut => _here is { _speaks: 740 or 742 };

    public static bool Speaking => Timeline.Runs ? Timeline.Now < _voiceEnds : _here?._voice.Playing ?? false;
    /// <summary>For the check of the times, which runs quicker than any sound.</summary>
    static double _voiceEnds;

    public static void Voice(int number)
    {
        if (_here is not { } here)
            return;
        here._voice.Stop();
        (here._speaks, _voiceEnds) = (number, 0);
        if (number == NoVoice || Pace.Skipping || !Settings.Now.Voices)
            return;
        string file = $"voice/v{number:D4}.ogg";
        if (((Choice.FxVoices && HasFxVoices ? here.Load(Fx + file) : null) ?? here.Load(file)) is not { } stream)
            return;
        here._voice.Stream = stream;
        here._voice.Play();
        _voiceEnds = Timeline.Now + stream.GetLength();
        Timeline.Note($"voice {number}, {stream.GetLength() * 60:0} long");
        here._lower = true;
    }

    /// <summary>A commander calls out the spell. The Saturn game never does; the recordings are of the PC-FX release.</summary>
    public static void Call(int spell, Member caster)
    {
        const int second = 200;
        int id = caster.Unit.Id >= second ? caster.Unit.Id - second : caster.Unit.Id;
        if (!Choice.SpellCalls || !HasFxVoices || !caster.IsCommander || spell >= CallOf.Length || !CallerOf.TryGetValue(id, out int person))
            return;
        var folder = Assets.File($"audio/{Fx}spell/p{person:D2}");
        if (Directory.Exists(folder) && Directory.GetFiles(folder, $"{CallOf[spell]:D2}_*.ogg").FirstOrDefault() is { } file)
            Play($"{Fx}spell/p{person:D2}/{Path.GetFileName(file)}");
    }

    /// <summary>The ground shakes in a story.</summary>
    public const int Quake = 38;

    public static void Hush()
    {
        _here?._voice.Stop();
        _voiceEnds = 0;
    }

    AudioStream? Load(string file)
    {
        if (_known.TryGetValue(file, out var known))
            return known;
        var path = Assets.File($"audio/{file}");
        if (!File.Exists(path))
            return null;
        AudioStream stream = file.EndsWith(".ogg") ? AudioStreamOggVorbis.LoadFromFile(path) : AudioStreamWav.LoadFromFile(path);
        return file.Contains("voice/") ? stream : _known[file] = stream;
    }
}
