using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>What lies flat over the map: HP and side of the figures, numbers that rise, and the pictures of spells.</summary>
public partial class Overlay(MapScene scene, Func<IMapView> view) : Control
{
    public Overlay() : this(null!, null!) { }

    const float RiseTime = .9f;
    static readonly Color[] Sides = [new(.3f, .6f, 1), new(.35f, .9f, .4f), new(1, .3f, .25f)];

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
    }

    readonly List<Rising> _rising = [];
    public List<Sprite> Sprites { get; } = [];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public void Rise(Vector2 cell, string text, Color colour) => _rising.Add(new Rising { Cell = cell, Text = text, Colour = colour });

    public override void _Process(double delta)
    {
        foreach (var r in _rising)
            r.Age += (float)delta;
        _rising.RemoveAll(r => r.Age > RiseTime);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var map = view();
        var seen = GetViewportRect().Grow(100);
        foreach (var m in scene.Visible)
            if (seen.HasPoint(map.PointOf(scene.PlaceOf(m))))
                Badge(map, m);
        foreach (var s in Sprites)
        {
            var size = s.Size * map.DotSize;
            DrawTextureRect(s.Picture, new Rect2(map.PointOf(s.Cell) - new Vector2(size.X / 2, size.Y + s.Lift * map.DotSize), size), false, s.Colour);
        }
        foreach (var r in _rising)
        {
            var at = map.PointOf(r.Cell) - new Vector2(0, 26 * map.DotSize + 40 * Mathf.Sqrt(r.Age / RiseTime));
            Write(at, r.Text, r.Colour, 32);
        }
    }

    void Badge(IMapView map, Member m)
    {
        var colour = Sides[(int)MapScene.SideOf(m.Unit)];
        var foot = map.PointOf(scene.PlaceOf(m));
        float d = map.DotSize;
        if (m.IsCommander)                  // a small pennant over the head
        {
            var top = foot + new Vector2(0, -27 * d);
            DrawColoredPolygon([top + new Vector2(-5 * d, -3 * d), top + new Vector2(5 * d, -3 * d), top + new Vector2(0, 2 * d)], new Color(0, 0, 0, .8f));
            DrawColoredPolygon([top + new Vector2(-3.6f * d, -2.3f * d), top + new Vector2(3.6f * d, -2.3f * d), top + new Vector2(0, 1.2f * d)], colour);
        }
        if (m.Hp >= 10)                     // unhurt: only the colour of the side
        {
            var pip = new Rect2(foot + new Vector2(5 * d, -3.5f * d), new Vector2(3.4f * d, 3.4f * d));
            DrawRect(pip, new Color(0, 0, 0, .8f));
            DrawRect(pip.Grow(-.6f * d), colour);
        }
        else
        {
            var box = new Rect2(foot + new Vector2(4 * d, -7 * d), new Vector2(6 * d, 7.5f * d));
            DrawRect(box, new Color(0, 0, 0, .8f));
            DrawRect(box.Grow(-.7f * d), colour with { A = .85f });
            DrawString(Skin.Font, box.Position + new Vector2(1 * d, 6.4f * d), m.Hp.ToString(), fontSize: Mathf.RoundToInt(8 * d));
        }
        string state = m.Has(MemberState.Sleep) ? "수면" : m.Has(MemberState.Mute) ? "침묵" : "";
        if (state != "")
            Write(foot - new Vector2(0, 24 * d), state, Skin.Yellow, 16);
    }

    void Write(Vector2 middle, string text, Color colour, int size)
    {
        var at = middle - new Vector2(Skin.Font.GetStringSize(text, fontSize: size).X / 2, 0);
        DrawStringOutline(Skin.Font, at, text, fontSize: size, size: 8, modulate: new Color(0, 0, 0, .9f));
        DrawString(Skin.Font, at, text, fontSize: size, modulate: colour);
    }
}
