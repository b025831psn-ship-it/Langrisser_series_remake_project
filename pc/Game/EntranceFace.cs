using Godot;

namespace Langrisser.Game;

/// <summary>One of the two portraits of an <see cref="Entrance"/>: it rushes in, strikes the other one and is drawn into the point where they met.</summary>
public partial class EntranceFace(string? name, bool right, Vector2 screen) : Node2D
{
    public EntranceFace() : this(null, false, Vector2.Zero) { }

    const int Enlarged = 5, Ghosts = 4, Below = 3;
    const float GhostTime = .022f, Recoil = 46, Sunk = .34f;

    readonly Sprite2D[] _pictures = new Sprite2D[Ghosts];
    Vector2 _whole, _home;

    public override void _Ready()
    {
        if (name == null)
            return;
        var picture = Assets.Dots($"portraits/{name}.png", Enlarged);
        _whole = picture.GetSize();
        // the card at the portrait's lower end strikes the other one; hair and helmets reach over it
        var image = Image.LoadFromFile(Assets.File($"portraits/{name}.png"));
        int row = image.GetHeight() - Below - 1;
        var card = Enumerable.Range(0, image.GetWidth()).Where(x => image.GetPixel(x, row).A > .5f).DefaultIfEmpty(0).ToList();
        float edge = (right ? card[0] : card[^1] + 1) * Enlarged;
        _home = new Vector2(screen.X / 2 - edge, screen.Y - _whole.Y + Below * Enlarged) + _whole / 2;
        for (int i = Ghosts - 1; i >= 0; i--)
            AddChild(_pictures[i] = new Sprite2D { Texture = picture, TextureFilter = TextureFilterEnum.Linear, Modulate = Colors.White with { A = i == 0 ? 1 : .32f / i } });
    }

    /// <param name="time">Since the beginning; at <see cref="Entrance.Impact"/> they meet.</param>
    public void Show(float time, Vector2 point)
    {
        if (name == null)
            return;
        int way = right ? 1 : -1;
        float after = time - Entrance.Impact, sunk = Mathf.Clamp((time - Entrance.SuckFrom) / Sunk, 0, 1);
        sunk *= sunk;
        for (int i = 0; i < Ghosts; i++)
        {
            float outside = Mathf.Clamp(1 - (time - i * GhostTime) / Entrance.Impact, 0, 1);
            float x = after < 0 ? (1 - Mathf.Pow(1 - outside, 2.2f)) * screen.X * .54f
                : Recoil * Mathf.Exp(-after * 9) * Mathf.Abs(Mathf.Sin(Mathf.Max(0, after - Entrance.Stop) * 17));
            var picture = _pictures[i];
            picture.Position = (_home + new Vector2(way * x, 0)).Lerp(point, sunk);
            picture.Scale = Vector2.One * (1 - sunk) * (after is >= 0 and < Entrance.Stop ? 1.03f : 1);
            picture.Rotation = 1.5f * sunk;
            picture.Visible = sunk < 1 && (i == 0 || after < 0);
        }
    }
}
