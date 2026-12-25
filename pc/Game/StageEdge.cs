using Godot;

namespace Langrisser.Game;

/// <summary>
/// What lies beyond the edge of the map: its own land once more, mirrored, with trees, rocks and shores, so that nothing ends
/// at a straight line. Only as far as the camera sees. How it fades: look/edge.gdshaderinc.
/// </summary>
public partial class StageView
{
    /// <summary>1: the land goes on and sinks into the dark. 0 (started with --edge 0) shows the dim ground of before, for comparing.</summary>
    static readonly int EdgeLook = OS.GetCmdlineUserArgs() is var a && Array.IndexOf(a, "--edge") is >= 0 and var i ? int.Parse(a[i + 1]) : 1;

    /// <summary>The bridge map of scenario 8. It counts as indoors for its light but has open sky.</summary>
    static bool IsValley(StageInfo stage) => stage.Map == 10;
    bool Valley => IsValley(_info);
    /// <summary>Rooms and caves end in the dark.</summary>
    static bool HasLandBeyond(StageInfo stage) => !stage.Indoor || IsValley(stage);
    bool LandBeyond => HasLandBeyond(_info);

    /// <summary>Above the ships of maps 18, 20 and 28 and below the last lies nothing but the sea, not one more ship.</summary>
    static bool SeaAbove(StageInfo stage) => stage.Map is 18 or 20 or 28;
    static bool SeaBelow(StageInfo stage) => stage.Map is 20 or 28;

    /// <summary>From which column to which only ships lie in the water. A ship is there once: beyond the edge there is open sea instead of its twin.</summary>
    static (float From, float To) Ships(StageInfo stage) => stage.Map switch
    {
        16 => (23.9f, stage.Width),
        18 => (0, 14.2f),
        20 or 28 => (0, stage.Width),
        _ => (-1, -1),
    };

    const float SeenBeyond = 7;
    readonly Dictionary<string, ShaderMaterial> _beyond = [];

    void SetEdge(ShaderMaterial m) => SetEdge(m, _info, _edgeDark);

    internal static void SetEdge(ShaderMaterial m, StageInfo stage, float dark = 1)
    {
        m.SetShaderParameter("edge_look", EdgeLook);
        m.SetShaderParameter("edge_dark", dark);
        m.SetShaderParameter("inside", new Vector4(stage.Inner[0], stage.Inner[1], stage.Inner[2], stage.Inner[3]));
        m.SetShaderParameter("sea_above", SeaAbove(stage));
        m.SetShaderParameter("sea_below", SeaBelow(stage));
        m.SetShaderParameter("ships", new Vector2(Ships(stage).From, Ships(stage).To));
        m.SetShaderParameter("gorge", IsValley(stage));
        m.SetShaderParameter("indoor", !HasLandBeyond(stage));
    }

    float _edgeDark = 1;

    /// <summary>Down among the figures the land beyond is seen up to the horizon and must not be dark.</summary>
    void DarkenEdge(float much)
    {
        if (much == _edgeDark)
            return;
        _edgeDark = much;
        _surfaces.ForEach(m => m.SetShaderParameter("edge_dark", much));
    }

    ShaderMaterial BeyondLook(string part)
    {
        if (!_beyond.TryGetValue(part, out var m))
        {
            _beyond[part] = m = Surface(part is "rock" or "tree" ? "tree" : part == "ground" ? "ground" : "cut");
            m.SetShaderParameter("own", false);
            if (part == "ground")
                EndRoads(m);
            if (part == "mountain")
                m.SetShaderParameter("low_cut", .06f);
        }
        return m;
    }

    /// <summary>The valley's stage has some of its floor beside the map too; it would shine through where the land sinks into the dark.</summary>
    int[] WithoutSideFloors(float[] p, int[] corners)
    {
        const float floor = -4;
        bool Beside(int[] t) => t.All(k => p[3 * k + 1] < floor) && (t.All(k => p[3 * k] <= _info.Inner[0]) || t.All(k => p[3 * k] >= _info.Inner[2]));
        return [.. corners.Chunk(3).Where(t => !Beside(t)).SelectMany(t => t)];
    }

    void EndRoads(ShaderMaterial m)
    {
        const int plain = 0, road = 2;
        var ground = _scene.Battle.Ground;
        var cells = Enumerable.Range(0, ground.Terrain.Length).ToLookup(i => ground.Terrain[i]);
        if (!cells[road].Any() || cells[plain].GroupBy(i => ground.Untouched[i]).MaxBy(g => g.Count()) is not { } grass)
            return;
        var roads = Image.CreateEmpty(ground.Width, ground.Height, false, Image.Format.R8);
        foreach (int i in cells[road])
            roads.SetPixel(i % ground.Width, i / ground.Width, Colors.White);
        m.SetShaderParameter("paths_end", true);
        m.SetShaderParameter("roads", ImageTexture.CreateFromImage(roads));
        m.SetShaderParameter("grass", new Vector2(grass.First() % ground.Width, grass.First() / ground.Width));
    }

    /// <summary>The eight places around the map: the lines at which it is mirrored.</summary>
    IEnumerable<(float? X, float? Z)> Sides()
    {
        foreach (float? x in new float?[] { null, _info.Inner[0], _info.Inner[2] })
            foreach (float? z in new float?[] { null, _info.Inner[1], _info.Inner[3] })
                if ((x != null || z != null) && !(SeaAbove(_info) && z == _info.Inner[1]) && !((SeaBelow(_info) || Valley) && z == _info.Inner[3]))
                    yield return (x, z);
    }

    bool Seen(Vector3 at) => at.X > _info.Inner[0] - SeenBeyond && at.X < _info.Inner[2] + SeenBeyond && at.Z > _info.Inner[1] - SeenBeyond && at.Z < _info.Inner[3] + SeenBeyond;

    /// <summary>
    /// Left and right a thing is mirrored. Above and below that would show its back, which was never drawn: there it is moved
    /// as a whole to where its mirrored middle lies. Ground and shores are mirrored on all sides.
    /// </summary>
    void AddBeyond(string part, float[] p, float[] n, float[] u, int[] corners)
    {
        int count = p.Length / 3;
        var body = part == "ground" ? null : Bodies(p, corners);
        var middle = new Dictionary<int, (float Low, float High, float Top, float Foot)>();
        if (body != null)
            for (int k = 0; k < count; k++)
            {
                var (low, high, top, foot) = middle.GetValueOrDefault(body[k], (999, -999, -999, 999));
                middle[body[k]] = (Math.Min(low, p[3 * k + 2]), Math.Max(high, p[3 * k + 2]), Math.Max(top, p[3 * k + 1]), Math.Min(foot, p[3 * k + 1]));
            }
        const float under = .02f;                           // what leans over the edge from inside lies in front
        const float standing = .35f, deep = -1;             // a valley's walls are land, not things that stand on it
        var ships = Ships(_info);
        foreach (var (x, z) in Sides())
        {
            var (places, slants, pictures, kept) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>());
            var known = new Dictionary<int, int>();             // only the corners that are needed, by their number in the stage
            bool Whole(int k) => body != null && middle[body[k]] is { Top: > standing, Foot: > deep };
            Vector3 PlaceOf(int k)
            {
                var (px, py, pz) = (p[3 * k], p[3 * k + 1], p[3 * k + 2]);
                if (x is { } line)
                    px = 2 * line - px;
                if (z is { } row)
                    pz = Whole(k) ? pz + 2 * row - middle[body![k]].Low - middle[body[k]].High
                        : 2 * row - pz;
                return new Vector3(px, py - under, pz - under);
            }
            int Corner(int k)
            {
                if (known.TryGetValue(k, out int at))
                    return at;
                places.Add(PlaceOf(k));
                slants.Add(new Vector3(x == null ? n[3 * k] : -n[3 * k], n[3 * k + 1], z == null || Whole(k) ? n[3 * k + 2] : -n[3 * k + 2]));
                pictures.Add(new Vector2(u[2 * k], u[2 * k + 1]));
                return known[k] = places.Count - 1;
            }
            for (int t = 0; t < corners.Length; t += 3)
            {
                var (a, b, c) = (corners[t], corners[t + 1], corners[t + 2]);
                if ((p[3 * a] + p[3 * b] + p[3 * c]) / 3 is var column && column > ships.From && column < ships.To)
                    continue;
                if (body != null && !Seen(PlaceOf(a)) && !Seen(PlaceOf(b)) && !Seen(PlaceOf(c)))
                    continue;
                bool turned = x != null != (z != null && !Whole(a));
                kept.AddRange(turned ? [Corner(a), Corner(b), Corner(c)] : [Corner(a), Corner(c), Corner(b)]);
            }
            if (kept.Count == 0)
                continue;
            AddShape(new Shape([.. places], [.. slants], [.. pictures], [.. kept]), BeyondLook(part), shadow: part != "ground" && !Valley);
        }
    }

    /// <summary>For each corner the number of the thing it belongs to: whatever touches is one thing.</summary>
    static int[] Bodies(float[] p, int[] corners)
    {
        var first = new Dictionary<(int, int, int), int>();
        var link = Enumerable.Range(0, p.Length / 3).ToArray();
        int Root(int k)
        {
            while (link[k] != k)
                k = link[k] = link[link[k]];
            return k;
        }
        for (int k = 0; k < link.Length; k++)
        {
            var place = (Mathf.RoundToInt(p[3 * k] * 50), Mathf.RoundToInt(p[3 * k + 1] * 50), Mathf.RoundToInt(p[3 * k + 2] * 50));
            if (!first.TryAdd(place, k))
                link[Root(k)] = Root(first[place]);
        }
        foreach (var t in corners.Chunk(3))
        {
            link[Root(t[1])] = Root(t[0]);
            link[Root(t[2])] = Root(t[0]);
        }
        return [.. link.Select((_, k) => Root(k))];
    }

    void AddTreesBeyond(MeshInstance3D tree)
    {
        foreach (var (x, z) in Sides())
        {
            var at = tree.Position;
            at = new Vector3(x is { } line ? 2 * line - at.X : at.X, at.Y, z is { } row ? 2 * row - at.Z + 1 : at.Z);
            if (Seen(at))
                _ground.AddChild(new MeshInstance3D { Mesh = tree.Mesh, Position = at, Scale = tree.Scale, MaterialOverride = BeyondLook("tree"), CastShadow = tree.CastShadow });
        }
    }
}
