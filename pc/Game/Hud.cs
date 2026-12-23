using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The standing panels over the map: turn and buttons, the figure under the cursor, the ground, the forecast of a fight.</summary>
public partial class Hud(Battle battle, Figures figures, Texts texts) : Control
{
    public Hud() : this(null!, null!, null!) { }

    public event Action? EndTurn, OpenMenu, SwitchView;

    readonly Label _turn = Skin.Label(""), _name = Skin.Label("", Skin.Yellow), _kind = Skin.Label(""), _values = Skin.Label("", Skin.Green),
        _more = Skin.Label(""), _ground = Skin.Label(""), _hint = Skin.Label("", null, 16), _banner = Skin.Label("", null, 96);
    readonly PanelContainer _top = Skin.Panel(WindowColour.Player), _unit = Skin.Panel(WindowColour.Player), _place = Skin.Panel(WindowColour.Player),
        _forecast = Skin.Panel(WindowColour.Dark);
    readonly TextureRect _face = Skin.Picture(null!, new Vector2(96, 96));
    readonly VBoxContainer _odds = new();
    readonly HBoxContainer _buttons = new();

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 10);
        _top.AddChild(bar);
        bar.AddChild(_turn);
        bar.AddChild(_buttons);
        _buttons.AddChild(Command("턴 종료", () => EndTurn?.Invoke()));
        _buttons.AddChild(Command("메뉴", () => OpenMenu?.Invoke()));
        _buttons.AddChild(Command("화면 전환", () => SwitchView?.Invoke()));
        Put(_top, LayoutPreset.TopLeft);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        row.AddChild(_face);
        var lines = new VBoxContainer { CustomMinimumSize = new Vector2(400, 0) };
        lines.AddThemeConstantOverride("separation", 0);
        foreach (var l in new[] { _name, _kind, _values, _more })
            lines.AddChild(l);
        row.AddChild(lines);
        _unit.AddChild(row);
        Put(_unit, LayoutPreset.BottomLeft);

        var place = new VBoxContainer();
        place.AddChild(_ground);
        place.AddChild(_hint);
        _place.AddChild(place);
        Put(_place, LayoutPreset.BottomRight);

        _forecast.AddChild(_odds);
        Put(_forecast, LayoutPreset.CenterTop);
        _forecast.Visible = _unit.Visible = false;

        _banner.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        _banner.GrowHorizontal = _banner.GrowVertical = GrowDirection.Both;
        _banner.AddThemeConstantOverride("outline_size", 16);
        _banner.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, .9f));
        _banner.Visible = false;
        AddChild(_banner);
    }

    void Put(PanelContainer p, LayoutPreset corner)
    {
        AddChild(p);
        p.SetAnchorsAndOffsetsPreset(corner, LayoutPresetMode.Minsize, 12);
        p.GrowHorizontal = corner switch
        {
            LayoutPreset.BottomRight => GrowDirection.Begin, LayoutPreset.CenterTop => GrowDirection.Both, _ => GrowDirection.End,
        };
        p.GrowVertical = corner is LayoutPreset.TopLeft or LayoutPreset.CenterTop ? GrowDirection.End : GrowDirection.Begin;
    }

    static Button Command(string text, Action action)
    {
        // no focus: otherwise Enter and the arrow keys would work the buttons instead of the map
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
        b.Pressed += action;
        foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
        {
            var box = new StyleBoxFlat
            {
                BgColor = state == "hover" ? new Color(1, .75f, .1f, .35f) : new Color(0, 0, 0, .35f),
                ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 2, ContentMarginBottom = 2,
            };
            b.AddThemeStyleboxOverride(state, box);
        }
        return b;
    }

    /// <summary>The buttons work only while the player gives orders.</summary>
    public bool Commands { set => _buttons.Modulate = value ? Colors.White : new Color(1, 1, 1, .35f); }

    public void ShowTurn()
    {
        _turn.Text = $"{battle.Save.Turn}턴";
        _top.Visible = battle.Save.Turn > 0;                 // not during the opening scene
        _top.ResetSize();
    }

    public void ShowGround(Cell? cell, string hint)
    {
        _place.Visible = cell != null || hint != "";
        _ground.Visible = cell != null;
        if (cell is { } c)
            _ground.Text = $"{TerrainNames[battle.Ground.TerrainAt(c)]}";
        _hint.Text = hint;
        _hint.Visible = hint != "";
        _place.ResetSize();
    }

    // the original shows terrain only as pictures
    static readonly string[] TerrainNames = ["평지", "황무지", "길", "숲", "비탈", "산", "물", "성", "바닥", "벽", "실내", "신전", "옥좌", "다리",
        "흔들다리", "하늘", "동굴", "용암", "묘지", "배 위", "강", "지붕", "뱃전", "모래", "거리", "이차원", "폐허", "높은 벽", "맵 밖"];

    public static readonly string[] Orders = ["전투", "돌격", "방어", "수동"];

    public void ShowUnit(Member? m)
    {
        _unit.Visible = m is not null;
        if (m is null)
            return;
        var u = m.Unit;
        _unit.AddThemeStyleboxOverride("panel", Skin.Window(MapScene.SideOf(u)));
        _face.Texture = figures.Icon(m);
        _name.Text = m.IsCommander ? texts.Name(u.Id) : $"{texts.Class(m.Class)} ({texts.Name(u.Id)} 부대)";
        var v = Combat.Values(battle, m, new Cell(m.X, m.Y));
        int cover = battle.Tables.TerrainDefence(battle.TroopType(m), battle.TerrainOf(m));
        _kind.Text = m.IsCommander ? $"{texts.Class(m.Class)}  레벨 {u.Level}" : v.A != 0 || v.D != 0 ? "지휘 범위 안" : "";
        _kind.Visible = _kind.Text != "";
        _values.Text = $"HP {m.Hp}  AT {v.At}{Plus(v.A)}  DF {v.Df}{Plus(v.D)}";
        var (a, d) = Combat.Bonus(battle, u);
        _more.Text = $"이동 {Movement.Points(battle, m)}  지형 {cover}%"
            + (m.IsCommander ? $"  MP {u.Mp}/{u.MaxMp}\n지휘 범위 {Math.Max(0, Combat.CommandRange(battle, u) - 1)}  수정 A+{a} D+{d}" : "");
        _unit.ResetSize();
        _unit.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, 12);
    }

    static string Plus(int v) => v == 0 ? "" : $"+{v}";

    /// <summary>What a fight is likely to cost both sides; null takes the window away.</summary>
    public void ShowForecast((Member Attacker, Cell From, Member Defender)? fight)
    {
        _forecast.Visible = fight != null;
        if (fight is not { } f)
            return;
        foreach (var child in _odds.GetChildren())
        {
            _odds.RemoveChild(child);
            child.QueueFree();
        }
        var (a, d) = Combat.Forecast(battle, f.Attacker, f.From, f.Defender);
        Side(f.Attacker, d);
        Side(f.Defender, a);
        _forecast.ResetSize();
        _forecast.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, 12);
        _forecast.Position += new Vector2(100, 0);       // clear of the buttons on the left

        void Side(Member m, Odds against)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 14);
            row.AddChild(Skin.Picture(figures.Icon(m), new Vector2(48, 48)));
            var name = Skin.Label(m.IsCommander ? texts.Name(m.Unit.Id) : texts.Class(m.Class), m == f.Attacker ? Skin.Yellow : Skin.Red);
            name.CustomMinimumSize = new Vector2(200, 0);
            row.AddChild(name);
            int left = Math.Max(0, m.Hp - against.Expected);
            row.AddChild(Skin.Label($"HP {m.Hp}"));
            row.AddChild(Skin.Label($"예상 {left}", left == 0 ? Skin.Red : left < m.Hp ? Skin.Yellow : Skin.Green));
            _odds.AddChild(row);
        }
    }

    public async Task Banner(string text, Color colour, double seconds)
    {
        _banner.Text = text;
        _banner.AddThemeColorOverride("font_color", colour);
        _banner.ResetSize();
        _banner.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        _banner.Visible = true;
        await Pace.Seconds(this, seconds);
        _banner.Visible = false;
    }
}
