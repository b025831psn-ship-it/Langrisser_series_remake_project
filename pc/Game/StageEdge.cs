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

    /// <summary>Rooms and caves end in the dark. The bridge map of scenario 8 counts as indoors for its light but has open sky.</summary>
    bool LandBeyond => !_info.Indoor || _info.Map == 10;

    /// <summary>Above the ships of maps 18 and 28 and below the second lies nothing but the sea, not one more ship.</summary>
    bool SeaAbove => _info.Map is 18 or 28;
    bool SeaBelow => _info.Map == 28;

    const float SeenBeyond = 7;
    readonly Dictionary<string, ShaderMaterial> _beyond = [];

    void SetEdge(ShaderMaterial m)
    {
        m.SetShaderParameter("edge_look", EdgeLook);
        m.SetShaderParameter("edge_dark", _edgeDark);
        m.SetShaderParameter("inside", new Vector4(_info.Inner[0], _info.Inner[1], _info.Inner[2], _info.Inner[3]));
        m.SetShaderParameter("sea_above", SeaAbove);
        m.SetShaderParameter("sea_below", SeaBelow);
        m.SetShaderParameter("indoor", !LandBeyond);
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
            if (part == "mountain")
                m.SetShaderParameter("low_cut", .06f);
        }
        return m;
    }

    /// <summary>The eight places around the map: the lines at which it is mirrored.</summary>
    IEnumerable<(float? X, float? Z)> Sides()
    {
        foreach (float? x in new float?[] { null, _info.Inner[0], _info.Inner[2] })
            foreach (float? z in new float?[] { null, _info.Inner[1], _info.Inner[3] })
                if ((x != null || z != null) && !(SeaAbove && z == _info.Inner[1]) && !(SeaBelow && z == _info.Inner[3]))
                    yield return (x, z);
    }

    bool Seen(float x, float z) => x > _info.Inner[0] - SeenBeyond && x < _info.Inner[2] + SeenBeyond && z > _info.Inner[1] - SeenBeyond && z < _info.Inner[3] + SeenBeyond;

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
        const float standing = .35f, deep = -1;             // a valley's walls are land, not things that stand on it
        foreach (var (x, z) in Sides())
        {
            var (places, slants) = (new Vector3[count], new Vector3[count]);
            var turned = new bool[count];
            for (int k = 0; k < count; k++)
            {
                var (px, py, pz, nx, nz) = (p[3 * k], p[3 * k + 1], p[3 * k + 2], n[3 * k], n[3 * k + 2]);
                if (x is { } line)
                    (px, nx) = (2 * line - px, -nx);
                bool whole = body != null && middle[body[k]] is { Top: > standing, Foot: > deep };
                if (z is { } row)
                    if (whole)
                        pz += 2 * row - middle[body![k]].Low - middle[body[k]].High;
                    else
                        (pz, nz) = (2 * row - pz, -nz);
                turned[k] = x != null != (z != null && !whole);
                (places[k], slants[k]) = (new Vector3(px, py - (body == null ? .01f : 0), pz), new Vector3(nx, n[3 * k + 1], nz));
            }
            var kept = new List<int>();
            foreach (var t in corners.Chunk(3))
                if (body == null || t.Any(k => Seen(places[k].X, places[k].Z)))
                    kept.AddRange(turned[t[0]] ? [t[0], t[1], t[2]] : [t[0], t[2], t[1]]);
            if (kept.Count == 0)
                continue;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = places;
            arrays[(int)Mesh.ArrayType.Normal] = slants;
            arrays[(int)Mesh.ArrayType.TexUV] = u.Chunk(2).Select(v => new Vector2(v[0], v[1])).ToArray();
            arrays[(int)Mesh.ArrayType.Index] = kept.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            _ground.AddChild(new MeshInstance3D
            {
                Mesh = mesh, MaterialOverride = BeyondLook(part),
                CastShadow = part == "ground" ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.DoubleSided,
            });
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
            if (Seen(at.X, at.Z))
                _ground.AddChild(new MeshInstance3D { Mesh = tree.Mesh, Position = at, Scale = tree.Scale, MaterialOverride = BeyondLook("tree"), CastShadow = tree.CastShadow });
        }
    }
}
