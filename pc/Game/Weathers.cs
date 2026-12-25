using Godot;

namespace Langrisser.Game;

/// <summary>What the light and the air of a map are like. Not in the original (the user's choice, 2026-12-25). As it stands here nothing differs from a map without it.</summary>
public sealed record Weather
{
    public Color Sun { get; init; } = new("ffe2b0");
    public float SunStrength { get; init; } = 1.55f;
    public Vector3 SunFrom { get; init; } = new(-12, 16, 9);
    public float Shadows { get; init; } = 1;
    public Color Shade { get; init; } = new("93a9e0");
    public float ShadeStrength { get; init; } = .56f;
    /// <summary>What lies beyond the edge of the map when the camera dives into a fight.</summary>
    public Color Sky { get; init; } = new("a9c4d8");
    /// <summary>Figures take no light; so much their colours change. Never far from 1: they have to be seen.</summary>
    public Vector3 Figures { get; init; } = Vector3.One;
    public Vector3 WaterLight { get; init; } = Vector3.One;
    public Vector3 WaterGlow { get; init; }
    /// <summary>How much pale cells and ranges shine by themselves, so that the dark does not swallow them.</summary>
    public float Marks { get; init; }
    /// <summary>How bright the cells are that cannot be chosen, as they are seen.</summary>
    public float Pale { get; init; } = .925f;

    public float Breeze { get; init; }
    public int Leaves { get; init; }
    public int Fireflies { get; init; }
    public bool Rain { get; init; }
    public float Mist { get; init; }
    /// <summary>The colour of birds; none if null.</summary>
    public Color? Birds { get; init; }
    /// <summary>Windows and rooms are lit, and fires burn.</summary>
    public bool Lit { get; init; }
    /// <summary>For caves and halls; only there, as the others only under the sky.</summary>
    public bool Inside { get; init; }

    /// <summary>The same in the pictures of fights; none leaves them as they are.</summary>
    public FightSky? Fights { get; init; }
    /// <summary>What lies over the map that is shown.</summary>
    public static Weather? Now { get; set; }

    static readonly Color White = new(1, .99f, .97f), Black = new(.29f, .26f, .34f);

    static readonly Weather Fair = new() { Breeze = 1, Leaves = 44, Birds = White };
    static readonly Weather Windy = Fair with { Breeze = 1.4f, Leaves = 60 };
    static readonly Weather Sea = Fair with { Breeze = 1.2f, Leaves = 0 };
    static readonly Weather Morning = new()
    {
        Fights = FightSky.Morning,
        Sun = new("ffe9cc"), SunStrength = 1.4f, SunFrom = new(-15, 12, 8), Shade = new("9db4e0"), ShadeStrength = .62f, Sky = new("c4d2dc"),
        WaterLight = new(.85f, .95f, 1), Mist = .1f, Breeze = .5f, Leaves = 14, Birds = White,
    };
    static readonly Weather Dusk = new()
    {
        Fights = FightSky.Dusk,
        Sun = new("ffa956"), SunStrength = 2.1f, SunFrom = new(-16, 9.5f, 6), Shade = new("9490d0"), ShadeStrength = .7f, Sky = new("d08a62"),
        Figures = new(1.05f, .97f, .9f), WaterLight = new(.95f, .72f, .78f), WaterGlow = new(.17f, .075f, .03f), Marks = .15f,
        Breeze = .6f, Leaves = 36, Birds = Black, Lit = true,
    };
    /// <summary>The ash-grey sky over the castle of the demons.</summary>
    static readonly Weather Gloomy = new()
    {
        Fights = FightSky.Gloomy,
        Sun = new("cfc8dc"), SunStrength = 1.0f, Shadows = .6f, Shade = new("9a98c8"), ShadeStrength = .6f, Sky = new("7d7f8a"),
        Figures = new(.96f, .95f, 1.01f), WaterLight = new(.6f, .62f, .76f), WaterGlow = new(.015f, .012f, .03f), Marks = .25f,
        Mist = .1f, Breeze = 1, Leaves = 18, Birds = Black, Lit = true,
    };
    static readonly Weather Fog = new()
    {
        Fights = FightSky.Fog,
        Sun = new("e8edf0"), SunStrength = 1.05f, Shadows = .55f, Shade = new("a9bad4"), ShadeStrength = .68f, Sky = new("b4c2cc"), Marks = .2f,
        Figures = new(.97f, .99f, 1), WaterLight = new(.62f, .82f, .86f), WaterGlow = new(.02f, .04f, .045f), Mist = .44f, Breeze = .3f, Birds = White,
    };
    static readonly Weather Wet = new()
    {
        Fights = FightSky.Wet,
        Sun = new("b4c6dc"), SunStrength = .72f, Shadows = .5f, Shade = new("8ba2c8"), ShadeStrength = .62f, Sky = new("6c7b89"), Marks = .4f, Pale = .8f,
        Figures = new(.93f, .97f, 1.02f), WaterLight = new(.5f, .62f, .68f), WaterGlow = new(.01f, .02f, .03f), Rain = true, Mist = .08f, Breeze = 1.4f, Leaves = 26,
    };
    static readonly Weather Night = new()
    {
        Fights = FightSky.Night,
        Sun = new("86a8ff"), SunStrength = .62f, SunFrom = new(11, 16, 8), Shade = new("5a76dc"), ShadeStrength = .56f, Sky = new("101c3c"), Marks = 1, Pale = .56f,
        Figures = new(.88f, .93f, 1.05f), WaterLight = new(.30f, .38f, .5f), WaterGlow = new(.015f, .03f, .055f), Breeze = .4f, Fireflies = 90, Lit = true,
    };
    /// <summary>Caves with torches on their walls.</summary>
    static readonly Weather Cave = new()
    {
        Sun = new("dcd4cc"), SunStrength = 1.45f, Shade = new("8c96cc"), ShadeStrength = .72f, Sky = new("0b1622"), Marks = .3f, Pale = .7f, Figures = new(.97f, .96f, .98f),
        Lit = true, Inside = true,
    };
    /// <summary>"No light at all falls in": the castle of the demons and the hall under it.</summary>
    static readonly Weather Demons = Cave with { Sun = new("b8a4dc"), SunStrength = 1.2f, Shade = new("8a78cc"), ShadeStrength = .76f, Mist = .07f };

    /// <summary>
    /// After what the story says before each scenario (texts, "briefing"). Halls of men and gods (13, 50, 57, 64, 70, 72, 73, 77, 84, 91, 92) stay as they are.
    /// </summary>
    static readonly Dictionary<int, Weather> Of_ = new[]
    {
        (Fair, new[] { 2, 4, 9, 10, 31, 37, 38, 39, 42, 43, 61, 63, 66, 71, 79, 82, 83 }),
        (Windy, [5, 8]),                        // the wind that carries the fire; the high bridge
        (Sea, [14, 15, 26, 27, 29]),
        (Morning, [3, 6, 17]),                  // after a night in the temple; deep in the forest
        (Dusk, [1, 12, 25, 28, 33, 41, 44, 49, 51, 52, 56, 62, 76, 80, 85]),       // 1: they stay the night afterwards. Ends and farewells
        (Night, [7, 48, 53, 58, 59, 75, 86]),   // 7: the map is painted at night. 48, 75: "a star that sets in the sea". 86: the night in the fort
        (Fog, [11, 40]),                        // the castle that shows only faintly in the lake
        (Wet, [18, 32, 34, 65, 90]),            // Sonia's revenge; "waiting for the storm to pass"
        (Gloomy, [19, 23, 35, 46, 54, 67, 87, 88]),
        (Cave, [16, 30, 45, 60, 69]),
        (Demons, [20, 21, 22, 24, 36, 47, 55, 68, 74, 78, 89]),
    }.SelectMany(g => g.Item2.Select(n => (n, g.Item1))).ToDictionary(x => x.n, x => x.Item2);

    /// <summary>
    /// Langrisser I, after its briefings, talks and maps: 1 the castle burns; 2 "whom we saw by day"; 3 "so late at night";
    /// 11 "how high the sky is"; 14 after the evening of 13; 15 the dragons break through at the coast. 12, the emperor's hall, stays as it is.
    /// </summary>
    static readonly Dictionary<int, Weather> OfFirst = new()
    {
        [1] = Dusk, [2] = Fair, [3] = Night, [4] = Fog, [5] = Windy, [6] = Wet, [7] = Morning, [8] = Fair, [9] = Windy, [10] = Fog,
        [11] = Fair, [13] = Dusk, [14] = Night, [15] = Sea, [16] = Cave, [17] = Gloomy, [18] = Gloomy, [19] = Demons, [20] = Demons,
    };

    /// <param name="indoor">A story may go from the open into a cave.</param>
    public static Weather? Of(int scenario, bool indoor) => (Assets.IsFirst ? OfFirst : Of_).GetValueOrDefault(scenario) is { } w && w.Inside == indoor ? w : null;
}

/// <summary>What can be lit on a stage. Places are given as they are drawn, in cells.</summary>
/// <param name="Fires">Baskets of fire on walls and beside gates.</param>
/// <param name="Rooms">Light without a flame of ours: in rooms, or where a torch is painted.</param>
/// <param name="Panes">Middles of windows whose dark panes shine.</param>
public sealed record StageLamps(Vector2[] Fires, Vector2[] Rooms, Vector2[] Panes)
{
    static readonly StageLamps None = new([], [], []);
    public static StageLamps Of(int stage) => Assets.IsFirst ? OfFirst.GetValueOrDefault(stage - StageInfo.First, None) : All.GetValueOrDefault(stage, None);
    public const int MostFires = 16, MostPanes = 32;           // as in look/mood.gdshaderinc

    static Vector2[] At(params float[] xy) => [.. xy.Chunk(2).Select(p => new Vector2(p[0], p[1]))];

    /// <summary>Of Langrisser I: baskets of stone; rooms without a roof, pools of lava, and torches that are painted burning.</summary>
    static readonly Dictionary<int, StageLamps> OfFirst = new()
    {
        [1] = new(At(13.5f, 12.2f, 16.5f, 12.2f, 21.5f, 6.2f, 21.5f, 11.2f), [], []),
        [3] = new([], At(5.5f, 4, 6.5f, 10.5f, 4.5f, 22.5f, 3.5f, 27, 20.5f, 8, 27.5f, 8, 20.5f, 13.8f, 27.5f, 13.8f, 18, 20, 26.5f, 19), []),
        [14] = new([], At(18.5f, 3, 27, 5.5f, 18.5f, 8.5f, 16.5f, 14.5f, 22.5f, 14.5f, 28.5f, 14.5f), []),
        [16] = new([], At(4.5f, 27.5f, 28.5f, 6, 22.3f, 3.7f, 27.5f, 15.5f, 17.5f, 15.5f, 11.5f, 24.5f, 6.7f, 21.3f, 4.7f, 6.1f, 19, 9), []),
        [17] = new(At(4.5f, 4.2f, 21.5f, 4.2f), [], []),
        [18] = new(At(9.5f, 3.2f, 23.5f, 3.2f, 12.5f, 6.2f, 20.5f, 6.2f, 6.5f, 8.2f, 26.5f, 8.2f, 4.5f, 15.2f, 22.5f, 15.2f), [], []),
        [19] = new(At(4.5f, 10.2f, 26.5f, 10.2f, 11.5f, 11.2f, 13.5f, 11.2f, 17.5f, 11.2f, 19.5f, 11.2f), At(5.5f, 2.5f, 10.5f, 2.5f, 20.5f, 2.5f, 25.5f, 2.5f, 11.5f, 28.5f, 19.5f, 28.5f), []),
        [20] = new(At(12.5f, 13.2f, 20.5f, 13.2f, 9.5f, 15.2f, 23.5f, 15.2f), At(13.5f, 3.5f, 19.5f, 3.5f, 6, 5.5f, 27, 5.5f, 14.5f, 11.5f, 18.5f, 11.5f, 12.5f, 20.5f, 20.5f, 20.5f, 6.5f, 23.5f, 26.5f, 23.5f, 13.5f, 26.5f, 19.5f, 26.5f, 6.5f, 28.5f, 26.5f, 28.5f), []),
    };

    static readonly Dictionary<int, StageLamps> All = new()
    {
        [1] = new([], At(4.6f, 17.4f, 18.6f, 16.4f, 19.6f, 26.4f, 2.6f, 28.4f),
            At(3.17f, 19.66f, 4.17f, 19.66f, 7.17f, 19.66f, 17.17f, 18.66f, 18.17f, 18.66f, 21.17f, 18.66f, 17.83f, 28.66f, 18.83f, 28.66f, 21.83f, 28.66f, 22.83f, 28.66f,
                1.17f, 30.66f, 2.17f, 30.66f, 5.17f, 30.66f, 6.17f, 30.66f)),
        [2] = new(At(10.6f, 4.5f, 21.4f, 4.5f, 10.5f, 13.2f, 14.5f, 13.2f, 17.5f, 13.2f, 21.5f, 13.2f, 11.5f, 24.3f, 14.5f, 24.3f, 17.5f, 24.3f, 20.5f, 24.3f, 12.4f, 30.6f, 19.6f, 30.6f), [], []),
        [9] = new([], At(21.6f, 7.4f, 34.6f, 4.8f, 47.6f, 10.4f, 25.6f, 20.4f, 41.6f, 20.4f),
            At(31.83f, 6.66f, 32.83f, 6.66f, 33.83f, 6.66f, 36.83f, 6.66f, 37.83f, 6.66f, 38.83f, 6.66f, 20.17f, 9.66f, 21.17f, 9.66f, 24.17f, 9.66f, 46.17f, 12.66f, 47.17f, 12.66f,
                50.17f, 12.66f, 24.17f, 22.66f, 25.17f, 22.66f, 28.17f, 22.66f, 40.17f, 22.66f, 41.17f, 22.66f, 44.17f, 22.66f)),
        [14] = new(At(12.5f, 11.3f, 15.5f, 11.3f, 16.5f, 11.3f, 19.5f, 11.3f, 3.5f, 18.3f, 9.5f, 18.3f, 19.5f, 18.3f, 22.5f, 18.3f, 28.5f, 18.3f, 3.5f, 7.3f, 28.5f, 7.3f), [], []),
        [16] = new(At(21.6f, 11.6f, 21.6f, 16.6f, 21.6f, 22.6f, 21.6f, 28.6f), At(28, 15, 28, 21),
            At(1.45f, 7.61f, 1.45f, 28.61f, 2.45f, 1.61f, 2.45f, 2.59f, 2.45f, 22.61f, 2.45f, 23.59f, 3.45f, 1.61f, 3.45f, 22.61f, 4.45f, 14.61f, 4.45f, 15.59f, 5.45f, 14.61f, 6.45f, 5.61f,
                6.45f, 6.59f, 6.45f, 26.61f, 6.45f, 27.59f, 7.45f, 5.61f, 7.45f, 26.61f, 8.45f, 16.61f, 9.45f, 16.61f, 10.45f, 16.61f, 11.45f, 16.61f)),
        [17] = new(At(2.5f, 28.4f, 7.5f, 28.4f, 12.5f, 28.4f, 15.5f, 28.4f, 20.5f, 28.4f, 25.5f, 28.4f, 12.5f, 24.4f, 15.5f, 24.4f, 6.4f, 9.5f, 9.4f, 11.6f, 11.6f, 11.6f, 17.4f, 11.6f, 20.5f, 11.6f), [], []),
        [19] = new([], At(11.1f, 25.7f, 28.7f, 25.7f, 7.1f, 35.7f, 27.1f, 37.7f, 5.1f, 41.7f, 8.3f, 18.6f, 19.2f, 25.6f), []),
        [24] = new(At(5.5f, 28.5f, 21.5f, 28.5f, 11.4f, 40.2f, 15.6f, 40.2f, 8.5f, 7.4f, 18.5f, 7.4f), [], []),
        [25] = new(At(8.5f, 16.3f, 18.5f, 16.3f, 11.5f, 8.4f, 15.5f, 8.4f, 11.5f, 21.3f, 15.5f, 21.3f, 9.5f, 30.3f, 17.5f, 30.3f), [], []),
        [26] = new([], [],
            At(1.45f, 12.61f, 1.45f, 21.61f, 2.45f, 7.61f, 3.45f, 7.61f, 6.45f, 10.61f, 6.45f, 11.59f, 6.45f, 19.61f, 6.45f, 20.59f, 7.45f, 10.61f, 7.45f, 19.61f, 10.45f, 12.61f, 10.45f, 21.61f,
                11.45f, 21.61f, 12.45f, 21.61f, 13.45f, 21.61f, 14.45f, 12.61f, 14.45f, 13.59f, 14.45f, 21.61f, 14.45f, 22.59f, 15.45f, 12.61f, 15.45f, 21.61f, 21.45f, 17.61f, 22.45f, 17.61f,
                22.45f, 18.59f, 23.45f, 17.61f)),
        [27] = new([], [],
            At(1.45f, 22.61f, 2.45f, 16.61f, 2.45f, 17.59f, 3.45f, 16.61f, 6.45f, 20.61f, 6.45f, 21.59f, 7.45f, 20.61f, 8.45f, 29.61f, 12.45f, 22.61f, 12.45f, 29.61f, 12.45f, 30.59f, 13.45f, 22.61f,
                13.45f, 29.61f, 14.45f, 22.61f, 14.45f, 23.59f, 15.45f, 22.61f)),
        [32] = new(At(19.5f, 1.6f, 25.5f, 1.6f, 19.5f, 7.6f, 25.4f, 8.5f, 19.5f, 14.6f, 22.5f, 15.6f, 28.5f, 8.9f, 31.5f, 8.9f, 25.5f, 12.6f, 33.6f, 4.6f, 33.5f, 14.7f), [], []),
        [34] = new([], At(3.2f, 13.7f, 6.8f, 12.7f, 29.2f, 13.7f, 30.9f, 17.7f, 27.2f, 18.7f, 5.1f, 28.7f, 5.1f, 30.7f, 26.2f, 28.7f, 27.3f, 10.7f, 30.2f, 31.7f), []),
    };
}
