using Godot;

namespace Langrisser.Game;

/// <summary>
/// The time of day and the weather of the map in the pictures of fights and of who casts a spell. It changes the light of a
/// <see cref="Mood"/>, never the picture; halls, caves and the graveyard keep their own.
/// </summary>
/// <param name="High">The sky above, <paramref name="Low"/> at the horizon, and how much of it takes the place of the painted one.</param>
/// <param name="Figures">What the figures' colours are multiplied with: much less than the ground's.</param>
public sealed record FightSky(Color Light, Color Shade, Color High, Color Low, float Mix, Color Haze, float HazeStrength, Color Figures)
{
    /// <summary>What the sun leaves of its shine; it stands low if <see cref="LowSun"/>.</summary>
    public Color Sun { get; init; } = Colors.Black;
    public bool LowSun { get; init; }
    public Color Shafts { get; init; } = Colors.Black;
    public float Mist { get; init; }
    public float Clouds { get; init; } = .5f;
    public float ShadowStrength { get; init; } = .42f;
    /// <summary>Pale air even over the near ground, behind the figures.</summary>
    public float Veil { get; init; }
    public bool Rain { get; init; }
    /// <summary>Stars, a moon and fireflies.</summary>
    public bool Stars { get; init; }

    public static readonly FightSky
        Morning = new(new(1.18f, 1.08f, .96f), new(.62f, .68f, .86f), new(.46f, .62f, .84f), new(1, .84f, .70f), .7f, new(.92f, .86f, .82f), .34f, Colors.White)
            { Sun = new Color(1, .8f, .55f) * .45f, LowSun = true, Shafts = new(.12f, .10f, .07f), Mist = .3f },
        Dusk = new(new(1.30f, .90f, .60f), new(.54f, .44f, .62f), new(.36f, .27f, .50f), new(1, .56f, .28f), .95f, new(.95f, .58f, .40f), .30f, new(1, .93f, .86f))
            { Sun = new Color(1, .55f, .22f) * .75f, LowSun = true, Shafts = new(.13f, .07f, .03f) },
        Night = new(new(.48f, .58f, .92f), new(.20f, .25f, .46f), new(.025f, .045f, .13f), new(.10f, .16f, .34f), 1, new(.12f, .17f, .32f), .35f, new(.84f, .89f, 1))
            { Sun = new Color(.35f, .45f, .7f) * .35f, Shafts = new(.015f, .025f, .05f), ShadowStrength = .5f, Stars = true, Veil = .22f },
        Wet = new(new(.74f, .82f, .90f), new(.42f, .49f, .60f), new(.25f, .29f, .35f), new(.50f, .56f, .62f), .95f, new(.52f, .59f, .65f), .45f, new(.92f, .95f, 1))
            { ShadowStrength = .2f, Rain = true, Mist = .2f, Veil = .06f },
        Fog = new(new(.94f, .99f, 1), new(.66f, .74f, .80f), new(.60f, .68f, .73f), new(.80f, .86f, .88f), .95f, new(.78f, .84f, .87f), .85f, new(.97f, .99f, 1))
            { ShadowStrength = .2f, Mist = .95f, Clouds = .2f, Veil = .24f },
        Gloomy = new(new(.88f, .83f, .94f), new(.47f, .45f, .60f), new(.27f, .25f, .34f), new(.56f, .50f, .55f), .95f, new(.50f, .46f, .54f), .35f, new(.95f, .94f, 1))
            { ShadowStrength = .28f, Mist = .2f, Clouds = .8f };

    public Mood Over(Mood m) => m.Clouds == 0 ? m : m with
    {
        Sky = this, Light = Light, Shade = Shade, Haze = Haze, HazeStrength = HazeStrength, SunColour = Sun, Shafts = Shafts, Clouds = Clouds, Mist = Mathf.Max(m.Mist, Mist),
        ShadowStrength = ShadowStrength, Wet = m.Wet || Rain,
        Sun = LowSun ? new(m.Sun.X, Mathf.Max(m.Horizon - 9, 8)) : m.Sun,
        Shadow = LowSun ? new(m.Shadow.X * 1.7f, .22f) : m.Shadow,
        Dust = Rain && !m.Wet ? new Color(.80f, .88f, .96f) : m.Dust * Figures with { A = 1 },
        Water = m.Water with { Glint = m.Water.Glint * (Rain || Mist > .9f ? .3f : 1) * Light },
        Specks = Stars ? (26, new Color(.80f, 1, .45f, .95f), new Vector2(3, -1.5f)) : Rain ? (0, default, default) : (m.Specks.Count, m.Specks.Colour * Light with { A = .7f }, m.Specks.Way),
    };
}
