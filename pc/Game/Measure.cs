using Godot;

namespace Langrisser.Game;

/// <summary>
/// For checks: `-- --measure FOLDER` beside anything else that plays the game. Looks at every picture whether words, figures and
/// signs lie over each other, on the frame of their window or outside of it, prints every such place once and keeps a picture.
/// </summary>
public partial class Measure(string folder) : Node
{
    public Measure() : this("") { }

    /// <summary>The frame's lines are five of its dots wide; words need a little more than that.</summary>
    const float Line = 25, Clear = 5, Apart = 7, Above = 3;

    readonly HashSet<string> _told = [];
    /// <summary>What comes up again and again in one window is one finding.</summary>
    public static string Doing { get; set; } = "";
    int _pictures;
    /// <summary>The smallest distances to the frame: left, top, right, bottom, for each kind of window.</summary>
    readonly SortedDictionary<string, float[]> _rooms = [];

    public static Measure? FromCommandLine()
    {
        var args = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(args, "--measure");
        if (i < 0)
            return null;
        Traces.On = true;
        Directory.CreateDirectory(args[i + 1]);
        return new Measure(args[i + 1]) { ProcessPriority = 1000 };
    }

    public override void _Process(double delta) => Look();

    sealed record Item(CanvasItem On, Traces.Kind Kind, string What, Rect2 Box, int Order);
    sealed record Pane(CanvasItem On, string Name, Rect2 Box, float Edge, int Order);

    static bool Shines(CanvasItem c)
    {
        for (Node? n = c; n is CanvasItem i; n = n.GetParent())
            if (i.Modulate.A < .1f)
                return false;
        return true;
    }

    HashSet<(object, string, Rect2)> _before = [];

    void Look()
    {
        var panes = new List<Pane>();
        var items = new List<Item>();
        var order = new Dictionary<CanvasItem, int>();
        Walk(GetTree().Root);
        foreach (var (on, mark) in Traces.All)
            if (order.TryGetValue(on, out int at) && Shines(on))
                items.Add(new(on, mark.Kind, mark.What, on.GetGlobalTransform() * mark.Box, at));

        // a window that has just opened gets its place a picture later
        var before = _before;
        _before = [.. panes.Select(p => ((object)p.On, "", p.Box)), .. items.Select(i => ((object)i.On, i.What, i.Box))];
        if (panes.Any(p => !before.Contains((p.On, "", p.Box))))
            return;
        items.RemoveAll(i => !before.Contains((i.On, i.What, i.Box)));

        var seen = items.Where(i => !panes.Any(p => p.Order > i.Order && p.Box.HasPoint(i.Box.GetCenter())))
            .Select(i => (Item: i, Pane: panes.LastOrDefault(p => p.Order <= i.Order && p.Box.Intersects(i.Box)))).ToList();
        var screen = GetViewport().GetVisibleRect();
        foreach (var (i, pane) in seen)
        {
            if (i.Kind == Traces.Kind.Picture)
                continue;
            if (pane == null)
            {
                if (!screen.Encloses(i.Box))
                    Tell("off the screen", i, null, pane);
                continue;
            }
            var room = Room(pane, i.Box);
            if (!_rooms.TryGetValue(pane.Name, out var least))
                _rooms[pane.Name] = least = [999, 999, 999, 999];
            for (int k = 0; k < 4; k++)
                least[k] = Math.Min(least[k], room[k]);
            if (room.Min() < Clear)
                Tell($"frame {room.Min():0}", i, null, pane);
        }
        for (int a = 0; a < seen.Count; a++)
            for (int b = a + 1; b < seen.Count; b++)
            {
                var (one, other) = (seen[a], seen[b]);
                if (one.Pane != other.Pane || one.Item.Kind == other.Item.Kind && one.Item.Kind != Traces.Kind.Text)
                    continue;
                var (x, y) = (one.Item.Box, other.Item.Box);
                var both = x.Intersection(y);
                if (both.Size.X > 1 && both.Size.Y > 1)
                    Tell($"over each other {both.Size.X:0}x{both.Size.Y:0}", one.Item, other.Item, one.Pane);
                else if ((one.Item.Kind == Traces.Kind.Text || other.Item.Kind == Traces.Kind.Text) && one.Item.What != "pointer" && other.Item.What != "pointer"
                         && x.GrowIndividual(Apart, 0, Apart, 0).Intersection(y).Size is { X: > 1, Y: > 8 } && one.Item.What.Length + other.Item.What.Length > 2)
                    Tell("close", one.Item, other.Item, one.Pane);
                else if ((one.Item.Kind == Traces.Kind.Text || other.Item.Kind == Traces.Kind.Text) && one.Item.What != "pointer" && other.Item.What != "pointer"
                         && x.GrowIndividual(0, Above, 0, Above).Intersection(y).Size is { X: > 8, Y: > .5f })
                    Tell("under", one.Item, other.Item, one.Pane);
            }

        void Walk(Node n)
        {
            if (n.IsQueuedForDeletion())
                return;
            if (n is CanvasItem c)
            {
                if (!c.Visible)
                    return;
                order[c] = order.Count;
                switch (c)
                {
                    case PanelContainer p when Shines(p):
                        panes.Add(new(p, NameOf(p), p.GetGlobalRect(), p.GetThemeStylebox("panel") is StyleBoxTexture { TextureMarginLeft: 40 } ? Line : 12, order[c]));
                        break;
                    case StatusBar s: panes.Add(new(s, "StatusBar", s.GetGlobalRect(), Line, order[c])); break;
                    case OrnateFrame o when Shines(o): panes.Add(new(o, o.GetType().Name, o.GetGlobalRect(), 5 * o.Dot, order[c])); break;
                    case Label l when Shines(l) && !(l.GetParent() is Button && l.ShowBehindParent): AddLabel(l, order[c]); break;
                    case Button b when Shines(b) && b.Text != "": AddButton(b, order[c]); break;
                    case TextureRect { Texture: { } t } r when Shines(r) && r.Size.X is > 8 and < 420 && r.Size.Y < 420:
                        items.Add(new(r, Traces.Kind.Picture, r.Size.Y == 2 * r.Size.X ? "pointer" : "picture", r.GetGlobalRect(), order[c]));
                        break;
                }
            }
            foreach (var child in n.GetChildren(true))
                Walk(child);
        }

        void AddLabel(Label l, int at)
        {
            int size = l.GetThemeFontSize("font_size");
            var lines = l.Text.Split('\n');
            float high = Skin.Font.GetHeight(size), step = high + l.GetThemeConstant("line_spacing"), all = high + (lines.Length - 1) * step;
            float top = l.VerticalAlignment switch { VerticalAlignment.Center => (l.Size.Y - all) / 2, VerticalAlignment.Bottom => l.Size.Y - all, _ => 0 };
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim() == "")
                    continue;
                float wide = Skin.Font.GetStringSize(lines[i], fontSize: size).X;
                float x = l.HorizontalAlignment switch { HorizontalAlignment.Center => (l.Size.X - wide) / 2, HorizontalAlignment.Right => l.Size.X - wide, _ => 0 };
                items.Add(new(l, Traces.Kind.Text, lines[i], l.GetGlobalTransform() * Traces.Ink(lines[i], new Vector2(x, top + i * step + Skin.Font.GetAscent(size)), size), at));
            }
        }

        void AddButton(Button b, int at)
        {
            int size = b.GetThemeFontSize("font_size");
            var box = b.GetThemeStylebox("normal");
            float left = box.GetMargin(Side.Left), room = b.Size.X - left - box.GetMargin(Side.Right), wide = Skin.Font.GetStringSize(b.Text, fontSize: size).X;
            float x = left + (b.Alignment == HorizontalAlignment.Center ? (room - wide) / 2 : 0);
            var baseline = new Vector2(x, (b.Size.Y - Skin.Font.GetHeight(size)) / 2 + Skin.Font.GetAscent(size));
            items.Add(new(b, Traces.Kind.Text, b.Text, b.GetGlobalTransform() * Traces.Ink(b.Text, baseline, size), at));
        }
    }

    static float[] Room(Pane p, Rect2 box) =>
        [box.Position.X - p.Box.Position.X - p.Edge, box.Position.Y - p.Box.Position.Y - p.Edge, p.Box.End.X - p.Edge - box.End.X, p.Box.End.Y - p.Edge - box.End.Y];

    static string NameOf(CanvasItem c)
    {
        var parts = new List<string>();
        for (Node? n = c; n != null; n = n.GetParent())
            if (n.GetType() is { Namespace: "Langrisser.Game" } t && t != typeof(Main) && t != typeof(Tour) && t != typeof(Windows) && !parts.Contains(t.Name))
                parts.Add(t.Name);
        var size = c is Control k ? k.Size : Vector2.Zero;
        return $"{Doing} {string.Join("<", parts)} {size.X:0}x{size.Y:0}".Trim();
    }

    void Tell(string what, Item one, Item? other, Pane? pane)
    {
        string kind = what.Split(' ')[0], window = pane?.Name ?? NameOf(one.On);
        string key = $"{kind}|{window}|{one.What}|{other?.What}";
        if (!_told.Add(key))
            return;
        static string Show(Item i) => $"'{i.What}' {i.Box.Position.X:0},{i.Box.Position.Y:0} {i.Box.Size.X:0}x{i.Box.Size.Y:0}";
        GD.Print($"MEASURE {what} | {window} | {Show(one)}{(other == null ? "" : " + " + Show(other))} | {_pictures}");
        if (_told.Count(k => k.StartsWith($"{kind}|{window}|")) <= 3)
            Keep();
    }

    ulong _kept;

    async void Keep()
    {
        if (DisplayServer.GetName() == "headless" || _kept == Engine.GetProcessFrames())
            return;
        _kept = Engine.GetProcessFrames();
        int n = _pictures++;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{folder}/{n:D3}.png");
    }

    public override void _ExitTree()
    {
        foreach (var (name, r) in _rooms)
            GD.Print($"ROOM left {r[0],4:0} top {r[1],4:0} right {r[2],4:0} bottom {r[3],4:0} | {name}");
    }
}
