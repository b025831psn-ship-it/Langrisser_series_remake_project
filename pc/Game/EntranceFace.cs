using Godot;

namespace Langrisser.Game;

/// <summary>One of the two framed faces of an <see cref="Entrance"/>: it comes in, faces the other one, strikes it and is drawn into the point where they met.</summary>
public partial class EntranceFace(string? name, bool right) : Node2D
{
    public EntranceFace() : this(null, false) { }

    /// <summary>The frame with the small face three times as large in it.</summary>
    const int Edge = 64 * 6, Ghosts = 4;
    const float GhostTime = .018f, Recoil = 40, Sunk = .2f;
    /// <summary>How far from the middle they face each other, how far they creep nearer meanwhile, how far they draw back: parts of the screen's width.</summary>
    const float Outside = .55f, Facing = .085f, Creep = .015f, Back = .05f;

    /// <summary>The way from the middle before they meet.</summary>
    static float Way(float t)
    {
        if (t < Entrance.Arrived)
            return Mathf.Lerp(Facing, Outside, Mathf.Pow(1 - Mathf.Max(t, 0) / Entrance.Arrived, 2));
        if (t < Entrance.BackFrom)
            return Facing - Creep * (t - Entrance.Arrived) / (Entrance.BackFrom - Entrance.Arrived);
        const float far = Facing - Creep + Back;
        if (t < Entrance.ChargeFrom)
            return Mathf.Lerp(far, Facing - Creep, Mathf.Pow(1 - (t - Entrance.BackFrom) / (Entrance.ChargeFrom - Entrance.BackFrom), 2));
        return far * (1 - Mathf.Pow(Mathf.Min(1, (t - Entrance.ChargeFrom) / (Entrance.Impact - Entrance.ChargeFrom)), 2));
    }

    readonly Node2D[] _pictures = new Node2D[Ghosts];

    public override void _Ready()
    {
        for (int i = Ghosts - 1; i >= 0; i--)
        {
            _pictures[i] = new Node2D { Modulate = Colors.White with { A = i == 0 ? 1 : .32f / i } };
            var picture = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
            Skin.AddPortrait(picture, name, new Rect2(-Edge / 2, -Edge / 2, Edge, Edge));
            _pictures[i].AddChild(picture);
            AddChild(_pictures[i]);
        }
    }

    /// <param name="time">Since the beginning; at <see cref="Entrance.Impact"/> they meet.</param>
    public void Show(float time, Vector2 point, float across)
    {
        int way = right ? 1 : -1;
        float after = time - Entrance.Impact, sunk = Mathf.Clamp((time - Entrance.SuckFrom) / Sunk, 0, 1);
        sunk *= sunk;
        for (int i = 0; i < Ghosts; i++)
        {
            float x = after < 0 ? Way(time - i * GhostTime) * across
                : Recoil * Mathf.Exp(-after * 11) * Mathf.Abs(Mathf.Sin(Mathf.Max(0, after - Entrance.Stop) * 21));
            var picture = _pictures[i];
            picture.Position = (point + new Vector2(way * (x + Edge / 2), 0)).Lerp(point, sunk);
            picture.Scale = Vector2.One * (1 - sunk) * (after is >= 0 and < Entrance.Stop ? 1.05f : 1);
            picture.Rotation = 2 * sunk;
            picture.Visible = sunk < 1 && (i == 0 || after < 0);
        }
    }
}
