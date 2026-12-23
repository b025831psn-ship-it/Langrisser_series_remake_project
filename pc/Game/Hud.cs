using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Buttons and text boxes on top of either screen.</summary>
public partial class Hud : CanvasLayer
{
    public event Action? EndTurn, Undo, SwitchView;

    Label _turn = null!, _terrain = null!, _name = null!, _detail = null!;
    Button _undo = null!, _switch = null!;
    TextureRect _face = null!;
    PanelContainer _unit = null!, _top = null!;

    public Hud() => Layer = 2;

    public override void _Ready()
    {
        var root = new Control { Theme = MakeTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        _top = Box(root, Control.LayoutPreset.TopLeft);
        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 14);
        _top.AddChild(bar);
        bar.AddChild(_turn = new Label());
        bar.AddChild(Command("턴 종료 (Enter)", () => EndTurn?.Invoke()));
        bar.AddChild(_undo = Command("되돌리기 (Z)", () => Undo?.Invoke()));
        bar.AddChild(_switch = Command("", () => SwitchView?.Invoke()));

        _unit = Box(root, Control.LayoutPreset.BottomLeft);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        _unit.AddChild(row);
        row.AddChild(_face = new TextureRect
        {
            CustomMinimumSize = new Vector2(96, 96), TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        });
        var text = new VBoxContainer { CustomMinimumSize = new Vector2(330, 0) };
        row.AddChild(text);
        text.AddChild(_name = new Label());
        _name.AddThemeFontOverride("font", GD.Load<FontFile>("res://fonts/NanumGothicBold.ttf"));
        _name.AddThemeFontSizeOverride("font_size", 24);
        text.AddChild(_detail = new Label());

        var help = Box(root, Control.LayoutPreset.BottomRight);
        var lines = new VBoxContainer();
        help.AddChild(lines);
        lines.AddChild(_terrain = new Label());
        var keys = new Label { Text = "왼쪽 클릭: 선택, 이동   오른쪽 클릭: 취소\n화면 이동: 방향키, 휠 버튼 끌기   휠: 확대\nTab: 그래픽 전환   F11: 전체 화면" };
        keys.AddThemeFontSizeOverride("font_size", 16);
        keys.Modulate = new Color(1, 1, 1, .7f);
        lines.AddChild(keys);
    }

    static Theme MakeTheme()
    {
        var theme = new Theme { DefaultFont = GD.Load<FontFile>("res://fonts/NanumGothic.ttf"), DefaultFontSize = 19 };
        StyleBoxFlat Style(Color fill, Color line, int margin) => new()
        {
            BgColor = fill, BorderColor = line, BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
            ContentMarginLeft = margin, ContentMarginRight = margin, ContentMarginTop = margin * .6f, ContentMarginBottom = margin * .6f,
        };
        var line = new Color(.78f, .7f, .48f, .8f);
        theme.SetStylebox("panel", "PanelContainer", Style(new Color(.04f, .07f, .16f, .78f), line, 16));
        theme.SetStylebox("normal", "Button", Style(new Color(.12f, .18f, .34f, .9f), line with { A = .35f }, 12));
        theme.SetStylebox("hover", "Button", Style(new Color(.2f, .3f, .54f, .95f), line, 12));
        theme.SetStylebox("pressed", "Button", Style(new Color(.08f, .12f, .24f, .95f), line, 12));
        theme.SetStylebox("disabled", "Button", Style(new Color(.1f, .12f, .2f, .6f), line with { A = .15f }, 12));
        return theme;
    }

    static PanelContainer Box(Control root, Control.LayoutPreset corner)
    {
        var p = new PanelContainer();
        root.AddChild(p);
        p.SetAnchorsAndOffsetsPreset(corner, Control.LayoutPresetMode.Minsize, 16);
        p.GrowHorizontal = corner == Control.LayoutPreset.BottomRight ? Control.GrowDirection.Begin : Control.GrowDirection.End;
        p.GrowVertical = corner == Control.LayoutPreset.TopLeft ? Control.GrowDirection.End : Control.GrowDirection.Begin;
        return p;
    }

    static Button Command(string text, Action action)
    {
        // no focus: otherwise Enter and the arrow keys would work the buttons instead of the map
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += action;
        return b;
    }

    public void ShowState(Battlefield field, bool saturn)
    {
        _turn.Text = $"{field.Turn}턴";
        _undo.Disabled = !field.CanUndo;
        _switch.Text = saturn ? "HD-2D로 보기 (Tab)" : "새턴판 그래픽 (Tab)";
        _top.ResetSize();
    }

    public void ShowTerrain(string name) => _terrain.Text = name == "" ? " " : $"지형: {name}";

    public void ShowUnit(Member? m, Battlefield field)
    {
        _unit.Visible = m is not null;
        if (m is null)
            return;
        var u = m.Unit;
        var side = u.Side == Battlefield.PlayerSide ? "아군" : u.AlliedWith(field.Scenario.Units[0]) ? "우군" : "적군";
        _face.Texture = new AtlasTexture
        {
            Atlas = Assets.Sprite(m.Sprite), Region = new Rect2(Assets.Frame(Facing.Down, 0) * 24, 0, 24, 24),
        };
        _name.Text = m.IsCommander ? u.Name : $"{m.ClassName} ({u.Name} 부대)";
        var who = m.IsCommander ? $"{side}  {m.ClassName}  레벨 {u.Level}  MP {u.Mp}" : $"{side}  용병";
        var moved = m.Moved ? "  (이동 완료)" : "";
        _detail.Text = $"{who}\nHP {m.Hp}   AT {m.At}   DF {m.Df}\n이동력 {m.Move}   지형 효과 {field.Defence(m)}%{moved}";
        _unit.ResetSize();
    }
}
