using System.Buffers.Binary;

namespace Langrisser.Rules;

/// <summary>
/// A saved game: what lasts between scenarios, and in the middle of a battle also units and ground. The original kept the
/// same (docs/program/01.md, "저장"), except for the last part of <see cref="SavedBattle"/>: it forgot what the scripts remember.
/// As there, the random numbers are not kept.
/// </summary>
/// <param name="Game">1 or 2, <see cref="Edition.Number"/>.</param>
public sealed record SavedGame(SaveData Save, SavedBattle? Battle, DateTime Time, int Game = 2)
{
    static byte[] MarkOf(int game) => game == 1 ? "LANG1PC1"u8.ToArray() : "LANG2PC1"u8.ToArray();

    /// <param name="began">What the player had before the preparations, to begin the scenario again.</param>
    public static SavedGame Of(Battle battle, ScenarioEvents events, SaveData began, DateTime time) =>
        new(new SaveData(battle.Save.Bytes), SavedBattle.Of(battle, events.State, began), time, battle.Edition.Number);

    /// <summary>Between two scenarios.</summary>
    public static SavedGame Of(SaveData save, DateTime time, Edition? edition = null) => new(new SaveData(save.Bytes), null, time, (edition ?? Edition.Second).Number);

    /// <summary>The battle as it was; only for a save from the middle of one.</summary>
    public (Battle Battle, ScenarioEvents Events) Resume(GameTables tables, ScenarioFile scenario, Rng rng, Fixes fixes)
    {
        var b = Battle ?? throw new InvalidOperationException("saved between scenarios");
        var ground = scenario.Map(b.Layer).NewGround();
        if (ground.Tile.Length != b.Tile.Length)
            throw new InvalidDataException("the map has another size");
        b.Tile.CopyTo(ground.Tile, 0);
        b.Terrain.CopyTo(ground.Terrain, 0);
        var battle = new Battle(tables, new SaveData(Save.Bytes), [.. b.Units.Select(u => new Unit(u))], ground, rng, fixes);
        var events = new ScenarioEvents(battle, scenario);
        events.State.Layer = b.Layer;
        events.State.Counter = b.Counter;
        events.State.Searched = b.Searched;
        b.StartCells.CopyTo(events.State.StartCells, 0);
        events.State.KeptCells.AddRange(b.KeptCells);
        return (battle, events);
    }

    /// <summary>The same scenario from its preparations.</summary>
    public SavedGame FromTheStart => Battle is { } b ? new(new SaveData(b.Began), null, Time, Game) : this;

    public byte[] Write()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(MarkOf(Game));
        w.Write(Time.ToUniversalTime().Ticks);
        w.Write(Save.Bytes);
        w.Write(Battle != null);
        if (Battle is { } b)
        {
            w.Write(b.Began);
            foreach (var u in b.Units)
                w.Write(u);
            w.Write(b.Tile.Length);
            w.Write(b.Tile);
            w.Write(b.Terrain);
            w.Write(b.Layer);
            w.Write(b.Counter);
            foreach (var c in b.StartCells)
            {
                w.Write(c.X);
                w.Write(c.Y);
            }
            w.Write(b.KeptCells.Length);
            foreach (var (id, x, y) in b.KeptCells)
            {
                w.Write(id);
                w.Write(x);
                w.Write(y);
            }
            w.Write(b.Searched);
        }
        w.Flush();
        uint sum = Sum(stream.ToArray());
        w.Write(sum);
        w.Flush();
        return stream.ToArray();
    }

    /// <summary>Null if the file is damaged or something else.</summary>
    public static SavedGame? Read(byte[] file)
    {
        const int mark = 8;
        if (file.Length < mark + 4)
            return null;
        int game = file.AsSpan(0, mark).SequenceEqual(MarkOf(1)) ? 1 : 2;
        if (!file.AsSpan(0, mark).SequenceEqual(MarkOf(game))
            || BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(file.Length - 4)) != Sum(file.AsSpan(0, file.Length - 4)))
            return null;
        using var r = new BinaryReader(new MemoryStream(file, mark, file.Length - mark));
        var time = new DateTime(r.ReadInt64(), DateTimeKind.Utc).ToLocalTime();
        var save = new SaveData(r.ReadBytes(SaveData.Size));
        if (!r.ReadBoolean())
            return new(save, null, time, game);
        var began = r.ReadBytes(SaveData.Size);
        byte[][] units = [.. Enumerable.Range(0, Rules.Battle.UnitCount).Select(_ => r.ReadBytes(Unit.Size))];
        int cells = r.ReadInt32();
        var (tile, terrain) = (r.ReadBytes(cells), r.ReadBytes(cells));
        var (layer, counter) = (r.ReadInt32(), r.ReadInt32());
        Cell[] start = [.. Enumerable.Range(0, Rules.Battle.UnitCount).Select(_ => new Cell(r.ReadInt32(), r.ReadInt32()))];
        (int, int, int)[] kept = [.. Enumerable.Range(0, r.ReadInt32()).Select(_ => (r.ReadInt32(), r.ReadInt32(), r.ReadInt32()))];
        const int sum = 4;
        bool searched = r.BaseStream.Length - r.BaseStream.Position > sum && r.ReadBoolean();        // older files end here
        return new(save, new SavedBattle(began, units, tile, terrain, layer, counter, start, kept, searched), time, game);
    }

    /// <summary>FNV-1a: finds files that were cut short or changed by accident.</summary>
    static uint Sum(ReadOnlySpan<byte> bytes)
    {
        uint sum = 2166136261;
        foreach (byte b in bytes)
            sum = (sum ^ b) * 16777619;
        return sum;
    }
}

/// <summary>The state of a battle in the player's phase, when nobody is in the middle of an action.</summary>
public sealed record SavedBattle(byte[] Began, byte[][] Units, byte[] Tile, byte[] Terrain, int Layer, int Counter, Cell[] StartCells, (int Id, int X, int Y)[] KeptCells,
    bool Searched = false)
{
    internal static SavedBattle Of(Battle battle, EventState state, SaveData began) => new((byte[])began.Bytes.Clone(), [.. battle.Units.Select(u => (byte[])u.Bytes.Clone())],
        (byte[])battle.Ground.Tile.Clone(), (byte[])battle.Ground.Terrain.Clone(), state.Layer, state.Counter,
        (Cell[])state.StartCells.Clone(), [.. state.KeptCells], state.Searched);
}
