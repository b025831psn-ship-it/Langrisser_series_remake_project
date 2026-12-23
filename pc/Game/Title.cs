using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The title picture with its menu.</summary>
public sealed class Title(Control screen, Texts texts)
{
    /// <summary>Whether to play at all, and if so from which saved game; none is a new one.</summary>
    public async Task<(bool Play, SavedGame? From)> Show(GameTables tables)
    {
        Sounds.Music(Sounds.MusicTitle);
        var back = new ColorRect { Color = Colors.Black };
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        screen.AddChild(back);
        var picture = new TextureRect
        {
            Texture = Assets.Texture("title.png"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        };
        picture.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        back.AddChild(picture);
        var windows = new Windows();
        back.AddChild(windows);
        await Pace.Frame(windows);
        var size = screen.GetViewportRect().Size;
        SavedGame? from = null;
        int answer;
        do
        {
            answer = await windows.Ask("", [new("처음부터"), new("불러오기", Saves.Any), new("끝내기")], mayCancel: false,
                near: new Vector2(size.X * .62f, size.Y * .55f));
            if (answer == 1)
                from = await Saves.AskLoad(windows, texts, tables);
        }
        while (answer < 0 || answer == 1 && from == null);
        back.QueueFree();
        return (answer != 2, from);
    }
}
