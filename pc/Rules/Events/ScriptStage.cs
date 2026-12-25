namespace Langrisser.Rules;

// Commands for the map, the view and the sound.
public sealed partial class ScenarioEvents
{
    /// <summary>00: moves the view at once (FE) or the cursor (FF, or to a unit), or hides the cursor (FD).</summary>
    IEnumerable<Show> MoveView(Command c)
    {
        const int hideCursor = 0xFD, view = 0xFE, cursor = 0xFF;
        switch (c[1])
        {
            case hideCursor: return [new HideCursor(c[2] != 0)];
            case view: return [new Camera(c.Cell(2))];
            case cursor: return MoveTheCursor(c.Cell(2));
            default:
                if (Battle.Find(c[1]) is not { } u)
                    return [];
                var (x, y) = SignedCell(u[0]);
                return MoveTheCursor(new(x, y));
        }
    }

    /// <summary>Only to cells of the map, and its first row and column do not count.</summary>
    IEnumerable<Show> MoveTheCursor(Cell to) =>
        to.X > 0 && to.Y > 0 && Battle.Ground.Inside(to) ? [new MoveCursor(to)] : [];

    IEnumerable<Show> SetMusic(bool forPlayer, int number)
    {
        if (forPlayer)
            Battle.Save.PlayerMusic = number;
        else
            Battle.Save.EnemyMusic = number;
        return [new Music(forPlayer, number, forPlayer == (State.Phase == Phase.Player))];
    }

    /// <summary>30: numbers 6, 7 and from 17 on (but 26) play nothing. Langrisser I names only its own, 17 to 20.</summary>
    IEnumerable<Show> PlayMovie(int number) => Battle.IsFirst || number is < 6 or > 7 and < 17 or 26 ? [new Movie(number)] : [];

    /// <summary>47. Only the unused scenes 101 and 107 name maps that do not exist.</summary>
    IEnumerable<Show> SwitchMap(int map, int layer)
    {
        if (layer >= Scenario.MapCount)
            return [];
        Battle.Save.Map = map;
        State.Layer = layer;
        Battle.Ground = Scenario.Map(layer).NewGround();
        Array.Clear(Battle.Cells.Side, 0, Math.Min(Occupancy.Size, Battle.Ground.Width * Battle.Ground.Height));
        Battle.Cells.WayMarks.Clear();
        Battle.Cells.LeftMarks.Clear();
        return [new ChangeMap(map, layer)];
    }

    IEnumerable<Show> SwitchColours(int map)
    {
        Battle.Save.Map = map;
        return [new ChangeColours(map)];
    }

    // --- tiles

    MapLayer Layer => _layer is { } known && known.Number == State.Layer ? known.Layer : (_layer = (State.Layer, Scenario.Map(State.Layer))).Value.Layer;
    (int Number, MapLayer Layer)? _layer;

    void SetTile(int x, int y, int tile, List<Cell> changed)
    {
        int at = Battle.Cells.Index(x, y);
        if (at >= Battle.Ground.Tile.Length)
            return;
        (Battle.Ground.Tile[at], Battle.Ground.Terrain[at]) = ((byte)tile, Layer.TerrainOf[tile]);
        changed.Add(new(x, y));
    }

    IEnumerable<Show> SetOneTile(Command c)
    {
        var changed = new List<Cell>();
        SetTile(c[1], c[2], c[3], changed);
        return [new ChangeTiles(changed)];
    }

    /// <summary>1F: cells that have the picture 255 look again as on the untouched map.</summary>
    IEnumerable<Show> RestoreTiles(Command c)
    {
        const int covered = 255;
        var changed = new List<Cell>();
        for (int y = c[2]; y <= c[4]; y++)
            for (int x = c[1]; x <= c[3]; x++)
                if (Battle.Cells.Index(x, y) is var at && at < Battle.Ground.Tile.Length && Battle.Ground.Tile[at] == covered)
                    SetTile(x, y, Layer.Tile[at], changed);
        return [new ChangeTiles(changed)];
    }

    /// <summary>
    /// 22: a fire eats its way down the map, two rows each turn. It goes only from burning cells to the ones below, not over
    /// water, walls, rooms, bridges and rivers, and everybody it reaches falls.
    /// </summary>
    IEnumerable<Show> SpreadFire(int untilTurn)
    {
        const int fire = 0x80;
        int row = 2 * Battle.Save.Turn - (State.Phase == Phase.Player ? 1 : 0);
        var ground = Battle.Ground;
        if (Battle.Save.Turn >= untilTurn || row >= ground.Height - 1)
            yield break;
        var changed = new List<Cell>();
        int y = Math.Max(1, row - 1);
        for (int x = 1; x < ground.Width - 1; x++)
        {
            int at = Battle.Cells.Index(x, y);
            if (ground.Terrain[at] is 6 or 9 or 10 or 13 or 20 || y != 1 && ground.Tile[at - ground.Width] != fire)
                continue;
            SetTile(x, y, fire, changed);
            if (Battle.Cells.Owner[at] >= Battle.UnitCount)
                continue;
            if (!Battle.IsFirst)
                Battle.Cursor.MoveTo(new Cell(x, y));
            Battle.Units[Battle.Cells.Owner[at]][Battle.Cells.Slot[at]].Hp = 0;
        }
        yield return new ChangeTiles(changed);
        foreach (var show in Aftermath.ClearFallen(Battle))
            yield return show;
    }

    /// <summary>
    /// 2F: the great bridge (11, 10) to (31, 20) breaks from right to left, one column at a time, with the pictures at
    /// 0x06073620. Whoever cannot fly falls. At last every rope bridge of the map is air.
    /// </summary>
    IEnumerable<Show> CollapseBridge()
    {
        const int left = 11, right = 31, top = 10, bottom = 20, ropeBridge = 14, air = 15;
        var ground = Battle.Ground;
        for (int x = right; x >= left; x--)
        {
            Battle.Cursor.MoveTo(new Cell(x, (top + bottom) / 2));
            var changed = new List<Cell>();
            for (int y = top; y <= bottom; y++)
            {
                SetTile(x, y, Battle.Tables.U8(Battle.Tables.At(0x06073620) + (y - top) * (right - left + 1) + x - left), changed);
                if (Battle.Cells.Index(x, y) is var at && at < ground.Terrain.Length)
                    ground.Terrain[at] = air;
            }
            yield return new ChangeTiles(changed);
            foreach (var m in Battle.Units.Where(u => u.OnMap).SelectMany(u => u.All).Where(m => m.Alive))
                if (Battle.Cells.Index(m) is var at && at < ground.Terrain.Length && ground.Terrain[at] == air
                    && Battle.Tables.MoveCost(Battle.TroopType(m), air) < 0)
                    m.Hp = 0;
            foreach (var show in Aftermath.ClearFallen(Battle))
                yield return show;
        }
        for (int i = 0; i < ground.Terrain.Length; i++)
            if (ground.Terrain[i] == ropeBridge)
                ground.Terrain[i] = air;
    }
}
