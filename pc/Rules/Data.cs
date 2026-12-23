using System.Text.Json;
using System.Text.Json.Serialization;

namespace Langrisser.Rules;

/// <summary>Number tables that hold for the whole game (rules.json). Row = troop type, column = terrain.</summary>
public sealed record RuleTables(int[][] MoveCost, int[][] Defence, string[] Terrains)
{
    public static RuleTables Load(string path) => Json.Read<RuleTables>(path);
}

/// <summary>One figure on the map: a commander or one troop of soldiers.</summary>
public sealed class Member
{
    [JsonPropertyName("class")] public int ClassId { get; set; }
    public string ClassName { get; set; } = "";
    public int TroopType { get; set; }
    public int Move { get; set; }
    public int At { get; set; }
    public int Df { get; set; }
    public int Hp { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string Sprite { get; set; } = "";
    [JsonIgnore] public bool Moved { get; set; }
    [JsonIgnore] public Facing Facing { get; set; }
    [JsonIgnore] public Unit Unit { get; set; } = null!;
    [JsonIgnore] public bool IsCommander => Unit.Members[0] == this;
    [JsonIgnore] public bool OnMap => X >= 0 && Hp > 0;
    [JsonIgnore] public Cell Cell { get => new(X, Y); set => (X, Y) = (value.X, value.Y); }
}

/// <summary>A commander with the troops under them. Members[0] is the commander.</summary>
public sealed class Unit
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Side { get; set; }
    public int Level { get; set; }
    public int Mp { get; set; }
    public int Command { get; set; }
    public int ABonus { get; set; }
    public int DBonus { get; set; }
    public List<Member> Members { get; set; } = [];

    /// <summary>Sides are bits; units that share one are allies (the villagers are 3, the player 1).</summary>
    public bool AlliedWith(Unit other) => (Side & other.Side) != 0;
}

public enum Facing { Down, Up, Left, Right }

public readonly record struct Cell(int X, int Y)
{
    public static readonly (int X, int Y, Facing Facing)[] Steps =
        [(0, -1, Facing.Up), (1, 0, Facing.Right), (0, 1, Facing.Down), (-1, 0, Facing.Left)];
}

public sealed class Scenario
{
    public int Width { get; set; }
    public int Height { get; set; }
    public int[] Terrain { get; set; } = [];
    public List<Unit> Units { get; set; } = [];

    public static Scenario Load(string path)
    {
        var s = Json.Read<Scenario>(path);
        foreach (var u in s.Units)
            foreach (var m in u.Members)
                m.Unit = u;
        return s;
    }
}

static class Json
{
    static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static T Read<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? throw new InvalidDataException(path);
}
