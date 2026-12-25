using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What lies flat over the map: the cursor, signs and HP of the figures, and numbers that rise. Spells are drawn by a <see cref="SpellLayer"/> in it.</summary>
public partial class Overlay(MapScene scene, Func<IMapView> view) : Control
{
    public Overlay() : this(null!, null!) { }

    /// <summary>One of the original's small pictures that stays until it is removed.</summary>
    /// <param name="Cell">Where somebody stands, and</param>
    /// <param name="Corner">the picture's upper left corner in dots from that of his.</param>
    public sealed record Sprite(Texture2D Picture, Vector2 Cell, Vector2 Corner);

    public List<Sprite> Sprites { get; } = [];
    readonly Texture2D _cursor = Assets.Texture("screen/cursor.png");
    double _time;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public override void _Process(double delta)
    {
        _time += delta;
        scene.RangeAge += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var map = view();
        var seen = GetViewportRect().Grow(100);
        if (!scene.Story && !scene.Casting)
            foreach (var m in scene.Visible)
                if (scene.PoseOf(m).Cell == null && seen.HasPoint(map.PointOf(scene.PlaceOf(m))))
                    Signs(map, m);
        if (!scene.Story)
            foreach (var place in scene.Secrets)
                Glitter(map, place);
        if (scene is { ShowsCursor: true, Cursor: { } c })
            DrawCursor(map, c);
        foreach (var s in Sprites)
        {
            float dot = Math.Max(1, MathF.Round(map.DotSize));
            var at = (map.PointOf(s.Cell) + new Vector2(s.Corner.X - 12, s.Corner.Y - 24) * dot).Round();
            DrawTextureRect(s.Picture, new Rect2(at, s.Picture.GetSize() * dot), false);
        }
        map.DrawSky(this);
    }

    /// <summary>A star of the map's dots that grows and shrinks, three on a cell one after the other. Not in the original.</summary>
    void Glitter(IMapView map, Cell cell)
    {
        const double life = .6;
        const int stars = 3, longest = 6;
        (int X, int Y)[] places = [(12, 8), (6, 16), (18, 17)];
        float glow = .45f + .2f * (float)Math.Sin(_time * Math.PI);
        DrawRect(map.BoxOf(cell), new Color(1, .85f, .2f, glow));
        float dot = Math.Max(1, MathF.Round(map.DotSize));
        var corner = (map.PointOf(new Vector2(cell.X, cell.Y)) - new Vector2(12, 24) * dot).Round();
        for (int i = 0; i < stars; i++)
        {
            double age = (_time / life + i) % stars;
            if (age >= 1)
                continue;
            int size = 1 + (int)(longest * Math.Sin(age * Math.PI));
            var center = corner + new Vector2(places[i].X, places[i].Y) * dot;
            for (int d = -size; d <= size; d++)
            {
                var colour = Math.Abs(d) <= size / 2 ? Colors.White : new Color(1, .9f, .3f);
                DrawRect(new Rect2(center + new Vector2(d, 0) * dot, dot, dot), colour);
                DrawRect(new Rect2(center + new Vector2(0, d) * dot, dot, dot), colour);
            }
        }
    }

    /// <summary>
    /// 0x0601A58C: over the 24 x 24 dots of a figure lie 3 x 3 tiles: his orders at the upper left of a commander, a sign
    /// that changes for whoever is under a spell at the upper right, below HP, before it E for whoever has acted and a
    /// blinking sign for the unit under the cursor.
    /// </summary>
    void Signs(IMapView map, Member m)
    {
        var ink = Letters.InkOf(m.Unit);
        float dot = Math.Max(1, MathF.Round(map.DotSize)), tile = Letters.Dots * dot;
        var corner = (map.PointOf(scene.PlaceOf(m)) + new Vector2(-1.5f * tile, -3 * tile + dot)).Round();
        void Sign(int n, int x, int y) => Letters.Draw(this, n, corner + new Vector2(x, y) * tile, tile, ink);

        int pictures = (int)(_time * 60);
        if (m.IsCommander)
            Sign(Letters.OrderMarks + m.Unit.Order, 0, 0);
        const UnitStatus spells = (UnitStatus)0x1E0F;
        bool stone = m.Has(MemberState.Petrified);
        if (stone || m.Has(MemberState.Sleep | MemberState.Mute) || (m.Unit.Status & spells) != 0
            || m.Unit.CharmedFrom != 0 && !m.Unit.Status.HasFlag(UnitStatus.Vampire))
            Sign(Letters.SpellMarks + pictures / 8 % 3, 2, 0);
        if (!stone && scene.ShowsRange && m.Unit == scene.Led)
            Sign(Letters.SoldierMark + pictures / (m.IsCommander ? 20 : 14) % 2, 0, 2);
        if (!stone && m.Has(MemberState.Acted))
            Sign(Letters.Acted, 1, 2);
        Sign(Letters.FigureHp + Math.Clamp(scene.HpOf(m), 0, 10), 2, 2);
    }

    /// <summary>0x0601D578, 0x06071DE0: four corners of 16 x 16 dots, turned, and in the middle what is to be done here.</summary>
    void DrawCursor(IMapView map, Cell cell)
    {
        const int side = 16, across = 16, frame = 5, struckFrame = 23, forbiddenFrame = 13;
        var shape = scene.Open is { } open && !open.Contains(cell) ? CursorSign.Forbidden : scene.Shape;
        int blink = (int)(_time * 60 / 16) % 2;
        int middle = shape switch
        {
            CursorSign.Boots => 2 + 8 * blink, CursorSign.Sword => 8 * blink, CursorSign.Bow => 1 + 8 * blink,
            CursorSign.Staff => 4 + 8 * blink, CursorSign.Struck => 6 + 8 * blink, CursorSign.Forbidden => 3 + 8 * blink, _ => -1,
        };
        int corner = shape switch { CursorSign.Struck => struckFrame, CursorSign.Forbidden => forbiddenFrame, _ => frame };
        var box = map.BoxOf(cell);
        float size = side * MathF.Round(box.Size.X / 24);
        var center = box.GetCenter().Round();
        // the frame's lines run along the edge of the cell, however large that is
        var out_ = (box.Size / 2 - Vector2.One * size * 12 / side).Round();

        Part(corner, -size - out_.X, -size - out_.Y, false, false);
        Part(corner, out_.X, -size - out_.Y, true, false);
        Part(corner, -size - out_.X, out_.Y, false, true);
        Part(corner, out_.X, out_.Y, true, true);
        if (middle >= 0)
            Part(middle, -size / 2, -size / 2, true, false);

        void Part(int picture, float x, float y, bool turnedX, bool turnedY)
        {
            var at = new Rect2(center + new Vector2(x, y), turnedX ? -size : size, turnedY ? -size : size);
            DrawTextureRectRegion(_cursor, at, new Rect2(picture % across * side, picture / across * side, side, side));
        }
    }
}
