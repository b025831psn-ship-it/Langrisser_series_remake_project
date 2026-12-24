using Godot;

namespace Langrisser.Game;

/// <summary>
/// SCENARIO CLEAR (0x060446DC) and GAME OVER (0x060448CC): two rows of letters fly in from both sides as one heap, spread
/// out, stand for a while, gather again at the other end and leave.
/// </summary>
public partial class FlyingLetters : Control
{
    public FlyingLetters() : this("", "") { }

    const string Pictures = "SCENARIOLGMV";
    const int Dot = 5, LetterWidth = 16, LetterHeight = 24, ScreenWidth = 320;
    /// <summary>The dark band behind them, and what of the original's screen lies above the wide one.</summary>
    const int BandTop = 0x40, BandBottom = 0x88, RowsAbove = 22;
    const int LeavePictures = 0x3E;

    sealed class Letter
    {
        public required int Picture, Y, Slot, End;
        public required int X, Patience;
        public int Pause;
        public Stage At;
    }

    enum Stage { Entering, Spreading, Waiting, Gathering, Leaving, Gone }

    readonly List<Letter> _letters = [];
    readonly Texture2D _sheet = Assets.Texture("screen/title_letters.png");
    bool _leave, _out;

    FlyingLetters(string above, string below)
    {
        Row(above, fromLeft: true);
        Row(below, fromLeft: false);

        void Row(string word, bool fromLeft)
        {
            int first = (ScreenWidth - word.Length * LetterWidth) / 2;
            for (int i = 0; i < word.Length; i++)
                _letters.Add(new Letter
                {
                    Picture = Pictures.IndexOf(word[i]), X = fromLeft ? -LetterWidth : ScreenWidth, Y = fromLeft ? 0x4C : 0x6C,
                    Slot = first + i * LetterWidth, End = fromLeft ? 0xD0 : 0x58, Patience = i * 4 + 4,
                });
        }
    }

    /// <param name="pictures">How long, in the screen's pictures, from the beginning until they leave.</param>
    public static async Task Fly(Node over, string above, string below, int pictures)
    {
        if (Pace.Skipping)
            return;
        var letters = new FlyingLetters(above, below);
        over.AddChild(letters);
        double owed = 0;
        for (int picture = 0; letters._letters.Exists(l => l.At != Stage.Gone);)
        {
            await Pace.Frame(letters);
            for (owed += letters.GetProcessDeltaTime(); owed >= 1 / 60.0; owed -= 1 / 60.0, picture++)
            {
                (letters._leave, letters._out) = (picture >= pictures, picture >= pictures + LeavePictures);
                letters._letters.ForEach(letters.Step);
            }
            letters.QueueRedraw();
        }
        letters.QueueFree();
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    /// <summary>0x06048088 to 0x06048174: 8 dots a picture on the way in and out, 8 dots every third picture between.</summary>
    void Step(Letter l)
    {
        const int stride = 8, pause = 2, middle = 0xA0, leftHeap = 0x40, rightHeap = 0xB8;
        switch (l.At)
        {
            case Stage.Entering:
                l.X += l.X < middle ? stride : -stride;
                if (l.X is leftHeap or rightHeap)
                    l.At = Stage.Spreading;
                break;
            case Stage.Spreading or Stage.Gathering when l.Pause > 0:
                l.Pause--;
                break;
            case Stage.Spreading or Stage.Gathering:
                l.Pause = pause;
                int goal = l.At == Stage.Spreading ? l.Slot : l.End;
                if (l.X == goal)
                    l.At = l.At == Stage.Spreading ? Stage.Waiting : Stage.Leaving;
                else
                    l.X += Math.Sign(goal - l.X) * stride;
                break;
            case Stage.Waiting when _leave && l.Patience-- <= 0:
                l.At = Stage.Gathering;
                break;
            case Stage.Leaving when _out:
                l.X += l.X < middle ? -stride : stride;
                if (l.X is < -2 * LetterWidth or > ScreenWidth + LetterWidth)
                    l.At = Stage.Gone;
                break;
        }
    }

    public override void _Draw()
    {
        float left = MathF.Round((Size.X - ScreenWidth * Dot) / 2);
        DrawRect(new Rect2(0, (BandTop - RowsAbove) * Dot, Size.X, (BandBottom - BandTop) * Dot), new Color(0, 0, 0, .5f));
        foreach (var l in _letters)
            DrawTextureRectRegion(_sheet, new Rect2(left + l.X * Dot, (l.Y - RowsAbove) * Dot, LetterWidth * Dot, LetterHeight * Dot),
                new Rect2(l.Picture * LetterWidth, 0, LetterWidth, LetterHeight));
    }
}
