using System.Text.Json;
using Godot;

namespace Langrisser.Game;

/// <summary>What is known about a stage besides its shapes (info.json): size, water, light, height of each cell.</summary>
public sealed record StageInfo(int Map, int Width, int Height, float[] Inner, StageWater? Water, float[][] CellHeight, bool Indoor = false, float Gain = 1)
{
    static readonly JsonSerializerOptions Names = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static StageInfo Load(string folder) =>
        JsonSerializer.Deserialize<StageInfo>(File.ReadAllBytes(Assets.File($"{folder}/info.json")), Names)!;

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
