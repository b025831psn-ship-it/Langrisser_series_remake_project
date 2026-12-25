using Godot;

namespace Langrisser.Game;

/// <summary>
/// Gives the picture of a tree volume: every row of dots bulges as deep as it is wide. Each point is moved forward and up
/// by the same amount, so from the slanted camera the tree looks exactly as drawn, but takes light and casts a shadow.
/// </summary>
public static class TreeShape
{
    const int Steps = 32;
    const float Depth = .75f;

    /// <param name="sheet">The picture that holds the tree.</param>
    /// <param name="part">Where in it, 0 to 1.</param>
    public static ArrayMesh Make(Image sheet, Rect2 part)
    {
        var size = (Vector2)sheet.GetSize();
        var image = sheet.GetRegion(new Rect2I((Vector2I)(part.Position * size).Round(), (Vector2I)(part.Size * size).Round()));
        int width = image.GetWidth(), height = image.GetHeight();
        // from the middle of the outermost dots, or the opposite edge of the sheet shows as a line
        var inner = new Rect2(part.Position + Vector2.One * .5f / size, part.Size - Vector2.One / size);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int y = 0; y <= Steps; y++)
        {
            int row = Math.Min(y * height / Steps, height - 1);
            var solid = Enumerable.Range(0, width).Where(x => image.GetPixel(x, row).A > .5f).ToList();
            float left = solid.Count == 0 ? 1 : (float)solid[0] / width, right = solid.Count == 0 ? 0 : (float)(solid[^1] + 1) / width;
            float middle = (left + right) / 2, radius = Math.Max((right - left) / 2, .02f);
            for (int x = 0; x <= Steps; x++)
            {
                var at = new Vector2(x, y) / Steps;
                float off = (at.X - middle) / radius;
                float bulge = MathF.Sqrt(Math.Clamp(1 - off * off, 0, 1)) * radius * Depth;
                st.SetUV(inner.Position + at * inner.Size);
                st.SetColor(new Color(MathF.Pow(1 - at.Y, 1.5f), 0, 0));       // how far the wind moves it
                st.AddVertex(new Vector3(at.X - .5f, 1 - at.Y + bulge, bulge));
            }
        }
        for (int y = 0; y < Steps; y++)
            for (int x = 0; x < Steps; x++)
            {
                if (Clear(image, x, y))
                    continue;
                int i = y * (Steps + 1) + x, below = i + Steps + 1;
                foreach (int k in new[] { i, i + 1, below, i + 1, below + 1, below })
                    st.AddIndex(k);
            }
        st.GenerateNormals();
        return st.Commit();
    }

    /// <summary>Whether nothing of the picture is seen in this part of the shape, nor close enough to be mixed in from far away.</summary>
    static bool Clear(Image image, int x, int y)
    {
        const int near = 4;
        int width = image.GetWidth(), height = image.GetHeight();
        for (int v = Math.Max(y * height / Steps - near, 0); v <= Math.Min((y + 1) * height / Steps + near, height - 1); v++)
            for (int u = Math.Max(x * width / Steps - near, 0); u <= Math.Min((x + 1) * width / Steps + near, width - 1); u++)
                if (image.GetPixel(u, v).A > 0)
                    return false;
        return true;
    }
}
