using Godot;

namespace Langrisser.Game;

/// <summary>
/// One of the two faces of an <see cref="Entrance"/>: the big portrait of the talks slides in from its side, stands in the
/// lower corner while the camera flies, and becomes the framed face on the fight's panel when that comes up.
/// </summary>
public partial class EntranceFace(string? name, bool right, bool framed) : Control
{
    public EntranceFace() : this(null, false, false) { }

    const float SlideTime = .26f, Enlarged = 3, Middle = 260, Below = 3, Drift = 34, Fading = .35f;
    const int Ghosts = 3;

    readonly TextureRect[] _pictures = new TextureRect[Ghosts];
    readonly Control _window = new() { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
    readonly Control _frame = new() { MouseFilter = MouseFilterEnum.Ignore };
    Rect2 _part, _place;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        if (name == null)
            return;
        (_place, _part) = (FightPanel.FaceOn(Size, right), Skin.FaceIn(name));
        AddChild(_window);
        for (int i = Ghosts - 1; i >= 0; i--)
        {
            _pictures[i] = new TextureRect
            {
                Texture = Assets.Dots($"portraits/{name}.png", (int)Enlarged), Modulate = Colors.White with { A = i == 0 ? 1 : .35f / i }, Visible = !framed,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Linear,
            };
            _window.AddChild(_pictures[i]);
        }
        Skin.AddPortrait(_frame, name, new Rect2(Vector2.Zero, _place.Size));
        AddChild(_frame);
    }

    /// <param name="time">Since the beginning.</param>
    /// <param name="shared">Since the panel has begun to come up; negative before.</param>
    public void Show(float time, float shared)
    {
        if (name == null)
            return;
        float home = Mathf.Clamp(shared / FightScreen.PanelTime, 0, 1);
        home = home * home * (3 - 2 * home);
        _frame.Position = _place.Position + new Vector2(framed ? Outside(time) : 0, 0);
        _frame.Modulate = Colors.White with { A = framed ? 1 : Mathf.Clamp((home - 1 + Fading) / Fading, 0, 1) };
        if (framed)
            return;
        // in the corner: the face's middle always as far from the edge, the lower end just out of sight
        var whole = _pictures[0].Texture.GetSize() / Enlarged;
        float drift = Drift * (1 - Mathf.Exp(-time)) * (right ? -1 : 1), middle = _part.GetCenter().X * Enlarged;
        var big = new Rect2((right ? Size.X - Middle : Middle) - middle + drift, Size.Y - (whole.Y - Below) * Enlarged, whole * Enlarged);
        var inner = _place.Grow(-Skin.FaceEdge);
        float scale = inner.Size.X / _part.Size.X;
        var small = new Rect2(inner.Position - _part.Position * scale, whole * scale);
        var seen = Between(new Rect2(Vector2.Zero, Size), inner, home);
        (_window.Position, _window.Size) = (seen.Position, seen.Size);
        for (int i = 0; i < Ghosts; i++)
        {
            var at = Between(big, small, home);
            (_pictures[i].Position, _pictures[i].Size) = (at.Position - seen.Position + new Vector2(Outside(time - i * .025f), 0), at.Size);
            _pictures[i].Visible = i == 0 || time < SlideTime + Ghosts * .025f;
        }
    }

    float Outside(float time) => (right ? 1 : -1) * Size.X * .5f * Mathf.Pow(1 - Mathf.Clamp(time / SlideTime, 0, 1), 2.4f);

    static Rect2 Between(Rect2 a, Rect2 b, float at) => new(a.Position.Lerp(b.Position, at), a.Size.Lerp(b.Size, at));
}
