using Godot;

namespace Langrisser.Game;

/// <summary>0x06027B50: six lines of the story over the map, without a window; they go when the screen gets dark.</summary>
public partial class StoryWords(IReadOnlyList<string> lines) : Control
{
    public StoryWords() : this([]) { }

    public const int Lines = 6;
    const int Column = 4, Row = 3, Step = 3, Across = 24, Down = 17;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        OrderWindows.Place(this, Column, Row, Across, Down);
    }

    public override void _Draw()
    {
        const int size = OrderWindows.LargeText;
        for (int i = 0; i < lines.Count; i++)
        {
            var at = new Vector2(0, Step * i * OrderWindows.Tile + size * .84f);
            DrawStringOutline(Skin.Font, at, lines[i], fontSize: size, size: 10, modulate: Colors.Black);
            Skin.Write(this, at, lines[i], size, shadow: false);
        }
    }
}
