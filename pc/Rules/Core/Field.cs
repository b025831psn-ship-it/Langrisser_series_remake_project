namespace Langrisser.Rules;

public readonly record struct Cell(int X, int Y)
{
    public int Distance(Cell o) => Math.Abs(X - o.X) + Math.Abs(Y - o.Y);
}

/// <summary>The ground of a battle: metatile (picture) and terrain of every cell. Events and spells may change it.</summary>
/// <param name="terrainOf">Terrain of each of the 256 pictures.</param>
/// <param name="broken">What each picture becomes when a spell smashes it.</param>
/// <param name="unbreakable">This picture in `broken` means that nothing happens (only in Langrisser I).</param>
public sealed class Ground(int width, int height, byte[] tile, byte[] terrain, byte[]? terrainOf = null, byte[]? broken = null, int unbreakable = -1)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Tile { get; } = tile;
    /// <summary>The pictures as the map has them before anything is smashed or changed.</summary>
    public byte[] Untouched { get; } = [.. tile];
    public byte[] Terrain { get; } = terrain;

    public bool Inside(Cell c) => c.X >= 0 && c.Y >= 0 && c.X < Width && c.Y < Height;
    public int Index(Cell c) => c.Y * Width + c.X;
    public int TerrainAt(Cell c) => Terrain[Index(c)];
    public int TileAt(Cell c) => Tile[Index(c)];

    /// <summary>0x0601A328: a meteor or an earthquake smashes the cell.</summary>
    public void Break(Cell c)
    {
        if (broken == null || terrainOf == null)
            return;
        byte tile = broken[Tile[Index(c)]];
        if (tile == unbreakable)
            return;
        (Tile[Index(c)], Terrain[Index(c)]) = (tile, terrainOf[tile]);
    }
}

/// <summary>The original's random numbers (0x06012F18). One generator for everything.</summary>
public sealed class Rng(int seed = 0)
{
    public int Value { get; set; } = seed & 0xFFFF;
    public int Next() => Value = (Value + 1) * 0x3D09 & 0xFFFF;
    /// <summary>0 to n - 1, as `rand16() % n`.</summary>
    public int Next(int n) => Next() % n;
}

/// <summary>Everything a battle consists of. The rules (Combat, Spells, Ai, Events, Turns) work on this.</summary>
public sealed class Battle(GameTables tables, SaveData save, Unit[] units, Ground ground, Rng rng, Fixes? fixes = null)
{
    public const int UnitCount = 20;
    public GameTables Tables { get; } = tables;
    public Edition Edition => Tables.Edition;
    /// <summary>Langrisser I is played, where some rules differ.</summary>
    internal bool IsFirst => Tables.IsFirst;
    public bool IsHero(int id) => Tables.IsHero(id);
    public SaveData Save { get; } = save;
    public Unit[] Units { get; } = units;
    public Ground Ground { get; set; } = ground;
    public Rng Rng { get; } = rng;
    public Fixes Fixes { get; } = fixes ?? Fixes.None;

    Occupancy? _cells;
    /// <summary>The original's own tables of the cells. Only events need them; see <see cref="Occupancy"/>.</summary>
    public Occupancy Cells => _cells ??= new Occupancy(this);

    /// <summary>
    /// Some script commands (24, 25, 26, 44, 51, 53, 54) put the number of the acting figure (0x0609CDA4) back to the commander's.
    /// If a soldier set off the event with his step, the rest of his turn is then the commander's: he looks for a target and
    /// strikes, and the soldier may go once more. Original bug, put right by <see cref="Fixes.CommanderTakesTurn"/>.
    /// </summary>
    internal bool CommanderTakesOver { get; set; }
    /// <summary>Whose turn goes on after events.</summary>
    internal Member GoesOn(Member m) => CommanderTakesOver && !Fixes[Fixes.CommanderTakesTurn] ? m.Unit[0] : m;

    /// <summary>
    /// Whether a unit goes on with the attack it has begun. Original bug, put right by <see cref="Fixes.LeaversFight"/>: if an
    /// event on the way or before the blow takes one of the two off the map, they fight all the same (0x06028764, 0x06021930).
    /// </summary>
    internal bool StillFights(Unit u) => u.OnMap || !u[0].Has(MemberState.Fallen) && !Fixes[Fixes.LeaversFight];

    MapCursor? _cursor;
    /// <summary>The cursor of the map and the command range it shows.</summary>
    public MapCursor Cursor => _cursor ??= new MapCursor(this);

    /// <summary>The figure on a cell, or null. Fallen and hidden ones do not count.</summary>
    public Member? At(Cell c)
    {
        foreach (var u in Units)
            if (u.OnMap)
                for (int k = 0; k < Unit.Members; k++)
                    if (u[k] is { Alive: true } m && m.X == c.X && m.Y == c.Y)
                        return m;
        return null;
    }

    /// <summary>The first unit with this number, on the map or not (0x0601CDEC).</summary>
    public Unit? Find(int id) => Array.Find(Units, u => u.Id == id);
    public int TroopType(Member m) => Tables.TroopType(m.Class);
    public int TerrainOf(Member m) => Ground.TerrainAt(new Cell(m.X, m.Y));
}
