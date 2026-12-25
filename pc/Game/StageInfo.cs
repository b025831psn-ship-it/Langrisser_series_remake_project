using System.Text.Json;
using Godot;

namespace Langrisser.Game;

/// <summary>What is known about a stage besides its shapes (info.json): size, water, light, height of each cell.</summary>
public sealed record StageInfo(int Map, int Width, int Height, float[] Inner, StageWater? Water, float[][] CellHeight, bool Indoor = false, float Gain = 1)
{
    static readonly JsonSerializerOptions Names = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// The stages are counted in the order in which the maps lie on the disc, the game counts its maps (0x0609C964)
    /// differently: the stage for each number of the game, from 1 on.
    /// </summary>
    static readonly int[] OfMap =
        [1, 3, 4, 5, 6, 8, 9, 10, 13, 14, 15, 27, 7, 12, 2, 21, 16, 20, 18, 19, 17, 37, 29, 22, 23, 24, 33, 25, 35, 28, 26, 32, 30, 31, 34, 36, 11, 38, 1, 39];
    /// <summary>Those of Langrisser I have the numbers of the game.</summary>
    public static string FolderOf(int map) => $"stages/map{(Assets.IsFirst ? map : OfMap[Math.Clamp(map, 1, OfMap.Length) - 1]):D2}";
    /// <summary>Added to the number of a stage of Langrisser I: what is known of single stages by their number means those of II.</summary>
    public const int First = 100;

    public static StageInfo Load(string folder) =>
        JsonSerializer.Deserialize<StageInfo>(File.ReadAllBytes(Assets.File($"{folder}/info.json")), Names)! is var info && Assets.IsFirst
            ? info with { Map = First + info.Map } : info;

    float At(int x, int y) => CellHeight[Math.Clamp(y, 0, Height - 1)][Math.Clamp(x, 0, Width - 1)];

    /// <summary>Between two cells, for somebody on the way, in between.</summary>
    public float HeightAt(Vector2 cell)
    {
        var (x, y) = (Mathf.FloorToInt(cell.X), Mathf.FloorToInt(cell.Y));
        var (u, v) = (cell.X - x, cell.Y - y);
        return Mathf.Lerp(Mathf.Lerp(At(x, y), At(x + 1, y), u), Mathf.Lerp(At(x, y + 1), At(x + 1, y + 1), u), v);
    }
}

/// <summary>Area: x0, z0, x1, z1 in cells. Colour: 0 to 255.</summary>
public sealed record StageWater(float Height, float[] Area, float[] Color);
