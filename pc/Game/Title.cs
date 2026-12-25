using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The title picture with its menu.</summary>
public sealed class Title(Control screen, Texts texts)
{
    /// <summary>
    /// 0x06010AAC: who chooses nothing for 599 pictures sees the opening, the next time the seven fights, then the
    /// opening again, and after each the title. That goes on until one is broken off or something is chosen; after that
    /// the title waits. Langrisser I has no fights there (0x06010AE0).
    /// </summary>
    const double Patience = 599 * Pace.Picture;
    static bool _seen, _fightsNext;
    /// <summary>In dots of the original: its menu stands at x = 213 in Langrisser II, at 32 in I (0x06010EF8), left of the picture.</summary>
    const float ToTheLeft = 213 - 32, Height = 224;

    /// <summary>Whether to play at all, and if so from which saved game; none is a new one.</summary>
    public async Task<(bool Play, SavedGame? From)> Show(GameTables tables, bool fromBlack = false)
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
        if (fromBlack)
            await Movies.Fade(back, toBlack: false);
        await Pace.Frame(windows);
        var size = screen.GetViewportRect().Size;
        SavedGame? from = null;
        int answer;
        do
        {
            var choice = windows.Ask("", [new("처음부터"), new("불러오기", Saves.Any), new("끝내기")], mayCancel: false, start: Saves.Any ? 1 : 0,
                near: new Vector2(size.X / 2 + 213 - (tables.IsFirst ? ToTheLeft * size.Y / Height : 0), size.Y * .68f), quiet: true, onTitle: true);
            if (!_seen && await Task.WhenAny(choice, Pace.Seconds(windows, Patience)) != choice)
            {
                windows.QueueFree();                // the menu goes, its answer never comes
                await Movies.Fade(back, toBlack: true);
                _seen = _fightsNext && !tables.IsFirst ? await Demo.Play(back, tables) : await Movies.Play(back, Movies.Opening, anyButton: true);
                _fightsNext = !_fightsNext;
                back.QueueFree();
                return await Show(tables, fromBlack: true);
            }
            _seen = true;
            answer = await choice;
            if (answer == 1)
                {
                await Movies.Fade(back, toBlack: true);
                var dark = back.GetChild(-1);
                var load = new LoadScreen(texts, tables);
                screen.AddChild(load);
                from = await load.Run();
                load.QueueFree();
                dark.QueueFree();
                if (from == null)
                    await Movies.Fade(back, toBlack: false);
            }
        }
        while (answer < 0 || answer == 1 && from == null);
        back.QueueFree();
        return (answer != 2, from);
    }
}
