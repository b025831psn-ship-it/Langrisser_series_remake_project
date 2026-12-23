using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What lies flat over the map: the cursor, signs and HP of the figures, numbers that rise, and the pictures of spells.</summary>
public partial class Overlay(MapScene scene, Func<IMapView> view) : Control
{
    public Overlay() : this(null!, null!) { }

    const float RiseTime = .9f;

    sealed class Rising
    {
        public required Vector2 Cell;
        public required string Text;
        public required Color Colour;
        public float Age;
    }

    /// <summary>A picture that stays until it is removed. Place in cells, Lift in original dots above the feet.</summary>
    public sealed class Sprite
    {
        public required Texture2D Picture;
        public required Vector2 Cell;
        public Vector2 Size;                // in original dots
        public float Lift;
        public Color Colour = Colors.White;
        /// <summary>Instead of size and lift: the upper left corner in dots from that of a figure standing there.</summary>
        public Vector2? Corner;
    }

    readonly List<Rising> _rising = [];
    public List<Sprite> Sprites { get; } = [];
    readonly Texture2D _cursor = Assets.Texture("screen/cursor.png");
    double _time;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public void Rise(Vector2 cell, string text, Color colour) => _rising.Add(new Rising { Cell = cell, Text = text, Colour = colour });

    public override void _Process(double delta)
    {
        _time += delta;
        scene.RangeAge += delta;
        foreach (var r in _rising)
            r.Age += (float)delta;
        _rising.RemoveAll(r => r.Age > RiseTime);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var map = view();
        var seen = GetViewportRect().Grow(100);
        if (!scene.Story)
            foreach (var m in scene.Visible)
                if (scene.PoseOf(m).Cell == null && seen.HasPoint(map.PointOf(scene.PlaceOf(m))))
                    Signs(map, m);
        if (scene is { ShowsCursor: true, Cursor: { } c })
            DrawCursor(map, c);
        foreach (var s in Sprites)
        {
            if (s.Corner is { } corner)
            {
                float dot = Math.Max(1, MathF.Round(map.DotSize));
                var at = (map.PointOf(s.Cell) + new Vector2(corner.X - 12, corner.Y - 24) * dot).Round();
                DrawTextureRect(s.Picture, new Rect2(at, s.Picture.GetSize() * dot), false, s.Colour);
                continue;
            }
            var size = s.Size * map.DotSize;
            DrawTextureRect(s.Picture, new Rect2(map.PointOf(s.Cell) - new Vector2(size.X / 2, size.Y + s.Lift * map.DotSize), size), false, s.Colour);
        }
        foreach (var r in _rising)
        {
            var at = map.PointOf(r.Cell) - new Vector2(0, 26 * map.DotSize + 40 * Mathf.Sqrt(r.Age / RiseTime));
            Write(at, r.Text, r.Colour, 32);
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
        if (m.Has(MemberState.Sleep | MemberState.Mute) || (m.Unit.Status & spells) != 0
            || m.Unit.CharmedFrom != 0 && !m.Unit.Status.HasFlag(UnitStatus.Vampire))
            Sign(Letters.SpellMarks + pictures / 8 % 3, 2, 0);
        if (scene.ShowsRange && m.Unit == scene.Led)
            Sign(Letters.SoldierMark + pictures / (m.IsCommander ? 20 : 14) % 2, 0, 2);
        if (m.Has(MemberState.Acted))
            Sign(Letters.Acted, 1, 2);
        Sign(Letters.FigureHp + Math.Clamp(m.Hp, 0, 10), 2, 2);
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

    void Write(Vector2 middle, string text, Color colour, int size)
    {
        var at = middle - new Vector2(Skin.Font.GetStringSize(text, fontSize: size).X / 2, 0);
        DrawStringOutline(Skin.Font, at, text, fontSize: size, size: 8, modulate: new Color(0, 0, 0, .9f));
        DrawString(Skin.Font, at, text, fontSize: size, modulate: colour);
    }
}
