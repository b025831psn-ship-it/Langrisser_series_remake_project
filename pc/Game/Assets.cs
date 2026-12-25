using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Reads the converted disc data. It lies in a "data" folder beside the program and is not part of it,
/// so the program itself holds nothing of the original game.
/// </summary>
public static class Assets
{
    static readonly Dictionary<(string, int), ImageTexture> Textures = [];
    const string FolderOfFirst = "lang1";
    /// <summary>Where the same name means something else in each game, so that nothing of the other one may be taken.</summary>
    static readonly string[] Own = ["original", "portraits", "units", "text", "stages", "maps", "audio/voice"];

    /// <summary>The game that is played. It is chosen once, before its title.</summary>
    public static Edition Edition { get; private set; } = Edition.Second;
    public static bool IsFirst => Edition.IsFirst;
    /// <summary>Both games lie in the same folder; Langrisser I, which not everybody has, in one of its own inside.</summary>
    public static bool Has(Edition game) => Directory.Exists(Path.Combine(Folder, game.IsFirst ? FolderOfFirst : "", "original"));

    public static void Choose(Edition game)
    {
        Edition = game;
        Textures.Clear();
    }

    public static GameTables Tables() => GameTables.Load(Original, Edition);
    public static ScenarioFile Scenario(int number) => ScenarioFile.Load(Original, number, Edition);

    public static string Folder { get; } = Path.Combine(
        OS.HasFeature("editor") ? ProjectSettings.GlobalizePath("res://..") : OS.GetExecutablePath().GetBaseDir(), "data");
    public static string Original => File("original");

    /// <summary>Langrisser I has what is different there in its own folder and shares everything else.</summary>
    public static string File(string name)
    {
        if (IsFirst)
        {
            var own = Path.Combine(Folder, FolderOfFirst, name);
            if (Array.Exists(Own, f => name.StartsWith(f)) || System.IO.File.Exists(own))
                return own;
        }
        return Path.Combine(Folder, name);
    }
    public static bool Exists(string name) => System.IO.File.Exists(File(name));
    public static T Json<T>(string name) =>
        System.Text.Json.JsonSerializer.Deserialize<T>(System.IO.File.ReadAllText(File(name)), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

    public static ImageTexture Texture(string name, bool mipmaps = false, Image.Format? format = null)
    {
        var image = Image.LoadFromFile(File(name)) ?? throw new FileNotFoundException(File(name));
        if (format is { } wanted)
            image.Convert(wanted);
        if (mipmaps)
            image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// A picture made of dots, each blown up to a square. Shown with smoothing it stays sharp at every window size and all
    /// its dots look equally large.
    /// </summary>
    public static ImageTexture Dots(string name, int enlarge)
    {
        if (!Textures.TryGetValue((name, enlarge), out var t))
        {
            var image = Image.LoadFromFile(File(name)) ?? throw new FileNotFoundException(File(name));
            image.Convert(Image.Format.Rgba8);
            image.FixAlphaEdges();          // smoothing would otherwise draw a dark rim from the clear dots
            image.Resize(image.GetWidth() * enlarge, image.GetHeight() * enlarge, Image.Interpolation.Nearest);
            Textures[(name, enlarge)] = t = ImageTexture.CreateFromImage(image);
        }
        return t;
    }

    /// <summary>One picture made of several laid over each other, dot on dot; smoothing then finds no edges between them.</summary>
    public static ImageTexture Dots(string name, int enlarge, params (string Name, Vector2I At)[] over)
    {
        var key = string.Join("|", over.Select(o => o.Name).Prepend(name));
        if (Textures.TryGetValue((key, enlarge), out var t))
            return t;
        Image Load(string n)
        {
            var image = Image.LoadFromFile(File(n)) ?? throw new FileNotFoundException(File(n));
            image.Convert(Image.Format.Rgba8);
            return image;
        }
        var whole = Load(name);
        foreach (var (piece, at) in over)
        {
            var image = Load(piece);
            whole.BlendRect(image, new Rect2I(Vector2I.Zero, image.GetSize()), at);
        }
        whole.FixAlphaEdges();
        whole.Resize(whole.GetWidth() * enlarge, whole.GetHeight() * enlarge, Image.Interpolation.Nearest);
        return Textures[(key, enlarge)] = ImageTexture.CreateFromImage(whole);
    }
}

/// <summary>Something read from the data that belongs to the game that is played; it is read when it is first wanted.</summary>
public sealed class OfGame<T>(Func<T> read)
{
    Edition? _of;
    T _value = default!;

    public T Value
    {
        get
        {
            if (_of != Assets.Edition)
                (_value, _of) = (read(), Assets.Edition);
            return _value;
        }
    }
}
