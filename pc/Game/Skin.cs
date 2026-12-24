using Godot;

namespace Langrisser.Game;

public enum WindowColour { Player = 0, Friend = 1, Enemy = 2, Dark = 3 }

/// <summary>The look of all windows: the original's golden frame and dot letters over a half transparent colour.</summary>
public static class Skin
{
    /// <summary>Of the frames and pointers, about as coarse as the figures on the map (chosen by the user); letters stay finer.</summary>
    const int Enlarge = 5, Edge = 8 * Enlarge;
    public const int TextSize = 32, SmallText = 16;
    public static readonly Color Yellow = new(1, .97f, .1f), Green = new(.35f, 1, .4f), Grey = new(.55f, .55f, .6f),
        Red = new(1, .45f, .38f);

    // 0x0607077C: half of the map plus half of these
    static readonly Color[] Fills =
        [new(.03f, 0, .25f, .5f), new(0, .72f, 0, .5f), new(.85f, 0, 0, .5f), new(.02f, .02f, .12f, .86f)];

    static FontFile? _font;
    static readonly Dictionary<WindowColour, StyleBoxTexture> Boxes = [];

    public static FontFile Font
    {
        get
        {
            if (_font == null)
            {
                _font = new FontFile();
                _font.LoadDynamicFont(Assets.File("font/neodgm.ttf"));
                _font.Antialiasing = TextServer.FontAntialiasing.Gray;
                _font.Hinting = TextServer.Hinting.None;
                _font.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
            }
            return _font;
        }
    }

    /// <summary>The frame with its middle filled, stretched like every window by its nine parts.</summary>
    public static StyleBoxTexture Window(WindowColour colour)
    {
        if (Boxes.TryGetValue(colour, out var box))
            return box;
        var frame = Image.LoadFromFile(Assets.File(colour == WindowColour.Dark ? "window/frame_silver.png" : "window/frame_gold.png"));
        frame.Convert(Image.Format.Rgba8);
        for (int y = 5; y < 19; y++)                    // all that the frame's lines leave free
            for (int x = 5; x < 19; x++)
                if (frame.GetPixel(x, y).A < .5f)
                    frame.SetPixel(x, y, Fills[(int)colour]);
        frame.Resize(24 * Enlarge, 24 * Enlarge, Image.Interpolation.Nearest);
        box = new StyleBoxTexture { Texture = ImageTexture.CreateFromImage(frame) };
        box.SetTextureMarginAll(Edge);
        box.ContentMarginLeft = box.ContentMarginRight = Edge + 4;
        box.ContentMarginTop = box.ContentMarginBottom = Edge - 2;
        return Boxes[colour] = box;
    }

    /// <summary>The original's orange "next" mark in the dots of the frames, or a quarter turned as the pointer of menus.</summary>
    public static ImageTexture Mark(bool pointer, bool large = false)
    {
        var mark = Image.LoadFromFile(Assets.File("window/next_mark.png"));
        mark.Convert(Image.Format.Rgba8);
        if (!large)
            mark.Resize(mark.GetWidth() / 2, mark.GetHeight() / 2, Image.Interpolation.Nearest);
        if (pointer)
            mark.Rotate90(ClockDirection.Counterclockwise);
        mark.Resize(mark.GetWidth() * Enlarge, mark.GetHeight() * Enlarge, Image.Interpolation.Nearest);
        return ImageTexture.CreateFromImage(mark);
    }

    /// <summary>White above, green below.</summary>
    public static Shader TitleLetters { get; } = new()
    {
        Code = """
            shader_type canvas_item;
            varying float y;
            void vertex() { y = VERTEX.y; }
            void fragment() { COLOR.rgb = y < 16.0 ? vec3(.85, .92, .88) : y < 24.0 ? vec3(.53, .94, .53) : vec3(.35, .75, .38); }
            """,
    };

    /// <summary>The window of the title's menu: a green line of one dot, a darker one inside it, small stars at the corners.</summary>
    public static StyleBoxTexture TitleWindow(int dot)
    {
        const int side = 16, corner = 5;
        Color light = new(.53f, .94f, .53f), dark = new(.16f, .35f, .19f), white = new(.85f, .92f, .88f), blue = new(0, .2f, .31f);
        var image = Image.CreateEmpty(side, side, false, Image.Format.Rgba8);
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                int a = Math.Min(x, side - 1 - x), b = Math.Min(y, side - 1 - y), edge = Math.Min(a, b), other = Math.Max(a, b);
                image.SetPixel(x, y, (edge, other) switch
                {
                    (0, 0) => Colors.Transparent, (0, 2) => dark, (2, 2) => blue, (_, 2) when other == 2 => white,
                    (0, _) => light, (1, 1) => dark, (1, 3) or (2, 3) => dark, (1, _) => dark, _ => blue,
                });
            }
        image.Resize(side * dot, side * dot, Image.Interpolation.Nearest);
        var box = new StyleBoxTexture { Texture = ImageTexture.CreateFromImage(image) };
        box.SetTextureMarginAll(corner * dot);
        box.SetContentMarginAll(corner * dot - dot);
        return box;
    }

    public static Theme MakeTheme()
    {
        var theme = new Theme { DefaultFont = Font, DefaultFontSize = TextSize };
        theme.SetStylebox("panel", "PanelContainer", Window(WindowColour.Player));
        theme.SetColor("font_shadow_color", "Label", new Color(.1f, .1f, .1f, .9f));
        theme.SetConstant("shadow_offset_x", "Label", 2);
        theme.SetConstant("shadow_offset_y", "Label", 2);
        theme.SetConstant("line_spacing", "Label", 6);
        var empty = new StyleBoxEmpty { ContentMarginLeft = 34, ContentMarginRight = 10, ContentMarginTop = 1, ContentMarginBottom = 1 };
        var bar = new StyleBoxFlat
        {
            BgColor = new Color(1, .75f, .1f, .28f), ContentMarginLeft = 34, ContentMarginRight = 10, ContentMarginTop = 1, ContentMarginBottom = 1,
        };
        foreach (var state in new[] { "normal", "disabled", "focus" })
            theme.SetStylebox(state, "Button", empty);
        foreach (var state in new[] { "hover", "pressed" })
            theme.SetStylebox(state, "Button", bar);
        theme.SetColor("font_disabled_color", "Button", Grey);
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            theme.SetColor(state, "Button", Colors.White);
        return theme;
    }

    /// <summary>The largest size, in whole dots of the letters, at which a text is not wider than that.</summary>
    public static int Fitting(string text, float width, int size)
    {
        const int dots = 16;
        while (size > dots && Font.GetStringSize(text, fontSize: size).X > width)
            size -= dots;
        return size;
    }

    public static Label Label(string text, Color? colour = null, int size = TextSize)
    {
        var l = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        if (colour is { } c)
            l.AddThemeColorOverride("font_color", c);
        return l;
    }

    public static PanelContainer Panel(WindowColour colour)
    {
        var p = new PanelContainer();
        p.AddThemeStyleboxOverride("panel", Window(colour));
        return p;
    }

    static readonly Dictionary<string, string> SmallFaces =
        System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Assets.File("portraits/small/small_faces.json")))!;

    /// <summary>The frame's width around a small face.</summary>
    public const int FaceEdge = 12;
    static readonly Dictionary<string, Rect2> FacesIn = [];

    /// <summary>The face, seen from the lower edge: hair and helmets reach up differently.</summary>
    static Rect2 MiddleOf(Vector2 portrait)
    {
        const int part = 96, below = 64;
        return new((portrait.X - part) / 2, portrait.Y - below - part, part, part);
    }

    /// <summary>Where the small face lies in its portrait: it was cut from it dot by dot.</summary>
    public static Rect2 FaceIn(string name)
    {
        if (FacesIn.TryGetValue(name, out var found))
            return found;
        var whole = Image.LoadFromFile(Assets.File($"portraits/{name}.png"));
        if (!SmallFaces.TryGetValue(name, out var file))
            return FacesIn[name] = MiddleOf(whole.GetSize());
        var small = Image.LoadFromFile(Assets.File($"portraits/small/{file}"));
        whole.Convert(Image.Format.Rgb8);
        small.Convert(Image.Format.Rgb8);
        byte[] w = whole.GetData(), s = small.GetData();
        int across = whole.GetWidth(), size = small.GetWidth(), high = small.GetHeight();
        const int step = 7;
        (int Off, Vector2I At) best = (int.MaxValue, Vector2I.Zero);
        for (int y = 0; y <= whole.GetHeight() - high; y++)
            for (int x = 0; x <= across - size; x++)
            {
                int off = 0;
                for (int v = step / 2; v < high && off < best.Off; v += step)
                    for (int u = step / 2; u < size; u += step)
                        for (int c = 0; c < 3; c++)
                            off += Math.Abs(w[((y + v) * across + x + u) * 3 + c] - s[(v * size + u) * 3 + c]);
                if (off < best.Off)
                    best = (off, new(x, y));
            }
        return FacesIn[name] = new Rect2(best.At, size, high);
    }

    /// <summary>The small face that belongs to a portrait, in a silver frame; for the few without one the face out of the portrait.</summary>
    public static void AddPortrait(Control to, string? name, Rect2 place)
    {
        const int edge = FaceEdge;
        if (name == null)
            return;
        Texture2D picture;
        if (SmallFaces.TryGetValue(name, out var small))
            picture = Assets.Texture($"portraits/small/{small}");
        else
        {
            var whole = Assets.Texture($"portraits/{name}.png");
            picture = new AtlasTexture { Atlas = whole, Region = MiddleOf(whole.GetSize()) };
        }
        to.AddChild(new TextureRect
        {
            Texture = picture, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Position = place.Position + new Vector2(edge, edge), Size = place.Size - 2 * new Vector2(edge, edge),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var frame = new Panel { Position = place.Position, Size = place.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
        var line = (StyleBoxTexture)Window(WindowColour.Dark).Duplicate();
        line.DrawCenter = false;
        frame.AddThemeStyleboxOverride("panel", line);
        to.AddChild(frame);
    }

    public static TextureRect Picture(Texture2D picture, Vector2 size) => new()
    {
        Texture = picture, CustomMinimumSize = size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
    };
}
