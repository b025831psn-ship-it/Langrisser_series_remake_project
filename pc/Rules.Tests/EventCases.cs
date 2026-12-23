using System.Buffers.Binary;
using System.IO.Compression;

namespace Langrisser.Rules.Tests;

/// <summary>What a case does; the numbers are those of tools/golden_events.py.</summary>
public enum CaseKind { Check, Command, Levels, Fight, Loot, Clear, Give, Create, Hide, ClearExp, Result, SaveHeroes, NewGame }

/// <summary>One case: a state, something to do, and the state the Python model came to.</summary>
/// <param name="Undefined">The original would do something undefined: there is no result, only no crash.</param>
/// <param name="Section">An event section made for this case; empty for the scenario's own.</param>
sealed record EventCase(int Number, CaseKind Kind, bool Undefined, int Scenario, byte[] Arguments, byte[] Answers, byte[] Fired, byte[] Section,
    byte[] Before, byte[] After)
{
    public static IEnumerable<EventCase> ReadAll(string file)
    {
        using var stream = new BufferedStream(new GZipStream(File.OpenRead(file), CompressionMode.Decompress), 1 << 20);
        var head = new byte[3];
        for (int n = 0; stream.ReadAtLeast(head, 3, throwOnEndOfStream: false) == 3; n++)
        {
            byte[] arguments = List(stream), answers = List(stream), fired = List(stream), section = List(stream);
            byte[] before = Read(stream, EventCaseState.Size), after = Read(stream, EventCaseState.Size);
            for (int i = 0; i < after.Length; i++)
                after[i] ^= before[i];
            yield return new(n, (CaseKind)head[0], head[1] != 0, head[2], arguments, answers, fired, section, before, after);
        }
    }

    static byte[] List(Stream s)
    {
        var length = Read(s, 2);
        return Read(s, length[0] << 8 | length[1]);
    }

    static byte[] Read(Stream s, int count)
    {
        var bytes = new byte[count];
        s.ReadExactly(bytes);
        return bytes;
    }
}

/// <summary>The bytes of tools/golden_events.py, state(): everything the events may change.</summary>
static class EventCaseState
{
    const int Units = 0, Save = Units + Battle.UnitCount * Unit.Size, Map = Save + SaveData.Size, Tile = Map + 2, Grid = 2048, Terrain = Tile + Grid,
        Owner = Terrain + Grid, Slot = Owner + Grid + 1, Side = Slot + Grid + 1, Who = Side + Grid + 1, Numbers = Who + 10, First = Numbers + 7,
        Kept = First + 2 * Battle.UnitCount, MostKept = 24, Hidden = Kept + 1 + 3 * MostKept, Walked = Hidden + 1 + 24;
    public const int Size = Walked + 3;
    const int Nobody = 255;

    public static ScenarioEvents Restore(byte[] s, ScenarioFile scenario, EventScript? script, Fixes? fixes = null)
    {
        int w = s[Map], h = s[Map + 1];
        var units = Enumerable.Range(0, Battle.UnitCount).Select(i => new Unit(s.AsSpan(Units + Unit.Size * i, Unit.Size))).ToArray();
        var ground = new Ground(w, h, s[Tile..(Tile + w * h)], s[Terrain..(Terrain + w * h)]);
        var battle = new Battle(GameData.Tables, new SaveData(s.AsSpan(Save)), units, ground, new Rng(U16(s, Numbers)), fixes);
        s.AsSpan(Owner, Grid + 1).CopyTo(battle.Cells.Owner);
        s.AsSpan(Slot, Grid + 1).CopyTo(battle.Cells.Slot);
        s.AsSpan(Side, Grid + 1).CopyTo(battle.Cells.Side);
        battle.Cells.Remember();

        var events = new ScenarioEvents(battle, scenario, script);
        var state = events.State;
        var who = s.AsSpan(Who, 10);
        state.Acting = who[0] == Nobody ? null : units[who[0]][who[1]];
        state.Target = who[2] == Nobody ? null : units[who[2]][who[3]];
        state.Trigger = who[4] == Nobody ? null : units[who[4]];
        (state.Phase, state.InOpening, state.Layer, state.Counter) = ((Phase)who[5], who[6] != 0, who[7], U16(s, Numbers + 2));
        var (viewX, viewY) = (who[8], who[9]);
        events.IsVisible = c => c.X >= viewX && c.X < viewX + 11 && c.Y >= viewY && c.Y < viewY + 9;
        for (int i = 0; i < Battle.UnitCount; i++)
            state.StartCells[i] = new(s[First + 2 * i], s[First + 2 * i + 1]);
        for (int i = 0; i < s[Kept]; i++)
            state.KeptCells.Add((s[Kept + 1 + 3 * i], s[Kept + 2 + 3 * i], s[Kept + 3 + 3 * i]));
        if (s[Hidden] != 0)
            state.Hidden = [.. Enumerable.Range(0, 8).Select(i => Hidden + 1 + 3 * i).Select(p => ((MemberState)s[p], (UnitStatus)U16(s, p + 1)))];
        return events;
    }

    public static byte[] Take(ScenarioEvents events)
    {
        var s = new byte[Size];
        var (battle, state) = (events.Battle, events.State);
        for (int i = 0; i < Battle.UnitCount; i++)
            battle.Units[i].Bytes.CopyTo(s, Units + Unit.Size * i);
        battle.Save.Bytes.CopyTo(s, Save);
        (s[Map], s[Map + 1]) = ((byte)battle.Ground.Width, (byte)battle.Ground.Height);
        battle.Ground.Tile.CopyTo(s, Tile);
        battle.Ground.Terrain.CopyTo(s, Terrain);
        battle.Cells.Owner.CopyTo(s, Owner);
        battle.Cells.Slot.CopyTo(s, Slot);
        battle.Cells.Side.CopyTo(s, Side);
        int Index(Unit? u) => u == null ? Nobody : Array.IndexOf(battle.Units, u);
        new[] { Index(state.Acting?.Unit), state.Acting?.Index ?? 0, Index(state.Target?.Unit), state.Target?.Index ?? 0, Index(state.Trigger),
            (int)state.Phase, state.InOpening ? 1 : 0, state.Layer }.Select(v => (byte)v).ToArray().CopyTo(s, Who);
        Put16(s, Numbers, battle.Rng.Value);
        Put16(s, Numbers + 2, state.Counter);
        s[Numbers + 4] = (byte)(int)events.Outcome.Kind;
        Put16(s, Numbers + 5, events.Outcome.Next);
        for (int i = 0; i < Battle.UnitCount; i++)
            (s[First + 2 * i], s[First + 2 * i + 1]) = ((byte)state.StartCells[i].X, (byte)state.StartCells[i].Y);
        s[Kept] = (byte)state.KeptCells.Count;
        for (int i = 0; i < Math.Min(MostKept, state.KeptCells.Count); i++)
            (s[Kept + 1 + 3 * i], s[Kept + 2 + 3 * i], s[Kept + 3 + 3 * i]) =
                ((byte)state.KeptCells[i].Id, (byte)state.KeptCells[i].X, (byte)state.KeptCells[i].Y);
        for (int i = 0; i < state.Hidden?.Count; i++)
        {
            s[Hidden] = 1;
            s[Hidden + 1 + 3 * i] = (byte)state.Hidden[i].State;
            Put16(s, Hidden + 2 + 3 * i, (int)state.Hidden[i].Status);
        }
        return s;
    }

    /// <summary>The first differences, in words. The view is input only.</summary>
    public static List<string> Compare(byte[] mine, byte[] model)
    {
        var list = new List<string>();
        int walked = model[Walked] << 16 | model[Walked + 1] << 8 | model[Walked + 2];
        for (int i = 0; i < Walked && list.Count < 8; i++)
        {
            int unit = i < Save ? (i - Units) / Unit.Size : -1, field = i < Save ? (i - Units) % Unit.Size : -1;
            byte a = mine[i], b = model[i];
            if (field is >= 0 and < 64 && field % 8 == 2 || i > Hidden && (i - Hidden) % 3 == 1)
                (a, b) = ((byte)(a & ~(int)MemberState.Shown), (byte)(b & ~(int)MemberState.Shown));
            // which way somebody looks after walking depends on his path, which the model does not have
            if (a == b || i is >= Who + 8 and < Who + 10 || field is 100 or 101 && (walked >> unit & 1) != 0)
                continue;
            // the model keeps the last member although there is no acting unit any more
            if (i == Who + 1 && mine[Who] == Nobody || i == Who + 3 && mine[Who + 2] == Nobody)
                continue;
            list.Add($"{Name(i, unit, field, model[Map])}: {a} instead of {b}");
        }
        return list;
    }

    static string Name(int i, int unit, int field, int width)
    {
        if (unit >= 0)
            return $"unit {unit} +{field}";
        foreach (var (start, name) in new[] { (Side, "side"), (Slot, "member"), (Owner, "owner"), (Terrain, "terrain"), (Tile, "tile") })
            if (i >= start && i < start + Grid + 1)
                return $"{name} ({(i - start) % width}, {(i - start) / width})";
        return i < Map ? $"save +{i - Save:X}" : $"state +{i - Who}";
    }

    static int U16(byte[] s, int at) => BinaryPrimitives.ReadUInt16BigEndian(s.AsSpan(at));
    static void Put16(byte[] s, int at, int v) => BinaryPrimitives.WriteUInt16BigEndian(s.AsSpan(at), (ushort)v);
}
