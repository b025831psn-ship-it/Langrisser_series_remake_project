using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Spells on the map, with the remastered dots of the original's pictures. Only the pictures are the original's: how they
/// move is made up here and not yet compared with the running game.
/// </summary>
public sealed class SpellPictures(Theatre stage)
{
    const int Enlarge = 2;      // the remastered pictures have twice as many dots as the original
    // first tiles of the pieces of each picture entry (data/magic, named entry_tile)
    static readonly string[] Balls = ["07_000", "07_004", "07_008", "07_012", "07_016"];

    Overlay Overlay => stage.Overlay;

    public async Task Play(int spell, Member caster, Cell at, IReadOnlyList<Member> hit)
    {
        Sounds.Effect(SoundOf(spell));
        switch (spell)
        {
            case Spells.MagicArrow or Spells.Fireball or Spells.Blast:
                foreach (var target in hit.Count > 0 ? hit.Select(stage.Scene.PlaceOf) : [new Vector2(at.X, at.Y)])
                    await Fly(stage.Scene.PlaceOf(caster), target);
                break;
            case Spells.Thunder:
                foreach (var m in hit)
                    await Strike(m);
                break;
            default:
                await Shine(hit, at, spell is >= Spells.Heal1 and <= Spells.ForceHeal2 ? Skin.Green
                    : spell <= Spells.Earthquake ? new Color(1, .6f, .3f) : new Color(.6f, .8f, 1));
                break;
        }
    }

    /// <summary>The effect that goes with a spell on the map.</summary>
    public static int SoundOf(int spell) => spell switch
    {
        Spells.MagicArrow => 29, Spells.Blast => 42, Spells.Thunder => 39, Spells.Fireball => 48, Spells.Meteor => 35,
        Spells.Blizzard => 25, Spells.Tornado => 36, Spells.TurnUndead => 43, Spells.Earthquake => 38, Spells.Heal1 => 47,
        Spells.Heal2 or Spells.ForceHeal2 or Spells.Sleep or Spells.Charm => 49, Spells.ForceHeal1 => 44,
        Spells.Protection1 or Spells.Protection2 => 41, Spells.Attack1 or Spells.Attack2 => 37,
        Spells.Teleport or Spells.Again => 46, Spells.Decline => 50, _ => 32,
    };

    static (Texture2D Picture, Vector2 Size) Piece(string name)
    {
        var t = Assets.Dots($"magic/{name}.png", 1);
        return (t, t.GetSize() / Enlarge);
    }

    async Task Animate(double seconds, Action<float> draw)
    {
        if (Pace.Skipping)
            seconds /= 8;
        for (double t = 0; t < seconds; t += Overlay.GetProcessDeltaTime())
        {
            draw((float)(t / seconds));
            await Pace.Frame(Overlay);
        }
    }

    /// <summary>A ball with a tail that grows smaller and redder.</summary>
    async Task Fly(Vector2 from, Vector2 to)
    {
        var balls = Balls.Select(b => Piece(b)).Select(p => new Overlay.Sprite { Picture = p.Picture, Size = p.Size, Cell = from, Lift = 8 }).Reverse().ToList();
        Overlay.Sprites.AddRange(balls);
        await Animate(.25 + from.DistanceTo(to) * .05, t =>
        {
            for (int i = 0; i < balls.Count; i++)
                balls[i].Cell = from.Lerp(to, Math.Clamp(t * 1.25f - .06f * (balls.Count - 1 - i), 0, 1));
        });
        foreach (var b in balls)
            Overlay.Sprites.Remove(b);
        await Flash(stage.Scene.Visible.Where(m => new Vector2(m.X, m.Y) == to));
    }

    async Task Strike(Member m)
    {
        var place = stage.Scene.PlaceOf(m);
        var column = Piece("08_000");
        var parts = Enumerable.Range(0, 4).Select(i => new Overlay.Sprite
        {
            Picture = column.Picture, Size = column.Size, Cell = place, Lift = i * column.Size.Y,
        }).ToList();
        Overlay.Sprites.AddRange(parts);
        await Animate(.35, t =>
        {
            foreach (var p in parts)
                p.Colour = Colors.White with { A = (int)(t * 8) % 2 == 0 ? 1 : .35f };
        });
        foreach (var p in parts)
            Overlay.Sprites.Remove(p);
        await Flash([m]);
    }

    async Task Flash(IEnumerable<Member> members)
    {
        var poses = members.ToDictionary(m => m, _ => new Pose { StillThere = true });
        foreach (var (m, p) in poses)
            stage.Scene.Poses[m] = p;
        await Animate(.25, t =>
        {
            foreach (var p in poses.Values)
                p.Flash = 1 - t;
        });
        foreach (var m in poses.Keys)
            stage.Scene.Poses.Remove(m);
    }

    async Task Shine(IReadOnlyList<Member> hit, Cell at, Color colour)
    {
        var light = Light(colour);
        var places = hit.Count > 0 ? hit.Select(stage.Scene.PlaceOf).ToList() : [new Vector2(at.X, at.Y)];
        var sprites = places.Select(p => new Overlay.Sprite { Picture = light, Cell = p, Size = new Vector2(24, 24) }).ToList();
        Overlay.Sprites.AddRange(sprites);
        await Animate(.7, t =>
        {
            foreach (var s in sprites)
                (s.Size, s.Lift, s.Colour) = (new Vector2(24, 40 * t + 4), 0, Colors.White with { A = Mathf.Sin(t * Mathf.Pi) });
        });
        foreach (var s in sprites)
            Overlay.Sprites.Remove(s);
    }

    /// <summary>A beam from the ground, made of dots.</summary>
    static ImageTexture Light(Color colour)
    {
        var image = Image.CreateEmpty(12, 12, false, Image.Format.Rgba8);
        for (int y = 0; y < 12; y++)
            for (int x = 0; x < 12; x++)
                image.SetPixel(x, y, colour.Lerp(Colors.White, x is > 3 and < 8 ? .6f : 0) with { A = (y + 1) / 14f * (x % 3 == 1 ? 1 : .6f) });
        return ImageTexture.CreateFromImage(image);
    }
}
