using Godot;

namespace Langrisser.Game;

/// <summary>The title picture with its menu.</summary>
public sealed class Title(Control screen, Texts texts)
{
    /// <summary>False: leave the game.</summary>
    public async Task<bool> Show()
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
        int answer;
        do
            answer = await windows.Ask($"시험판 3   시나리오 1 「{texts.Title(1)}」", [new("시작"), new("끝내기")], mayCancel: false,
                near: new Vector2(size.X * .62f, size.Y * .55f));
        while (answer < 0);
        back.QueueFree();
        return answer == 0;
    }
}
