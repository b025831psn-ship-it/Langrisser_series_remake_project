using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Reads the converted disc data. It lies in a "data" folder beside the program and is not part of it,
/// so the program itself holds nothing of the original game.
/// </summary>
public static class Assets
{
    static readonly Dictionary<string, Texture2D> Sprites = [];

    public static string Folder { get; } = Path.Combine(
        OS.HasFeature("editor") ? ProjectSettings.GlobalizePath("res://..") : OS.GetExecutablePath().GetBaseDir(), "data");

    public static string File(string name) => Path.Combine(Folder, name);

    public static ImageTexture Texture(string name, bool mipmaps = false)
    {
        var image = Image.LoadFromFile(File(name)) ?? throw new FileNotFoundException(File(name));
        if (mipmaps)
            image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Six 24x24 frames in a row: side, front, back, two steps each.</summary>
    public static Texture2D Sprite(string name)
    {
        if (!Sprites.TryGetValue(name, out var t))
            Sprites[name] = t = Texture($"sprites/{name}.png");
        return t;
    }

    public static int Frame(Facing facing, int step) =>
        step + facing switch { Facing.Down => 2, Facing.Up => 4, _ => 0 };
}
