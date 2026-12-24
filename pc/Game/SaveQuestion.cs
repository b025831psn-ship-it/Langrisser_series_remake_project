using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>0x0603C10C: "do you want to save?", in the menu of the map and when the preparations are over.</summary>
public partial class SaveQuestion(Texts texts, Func<SavedGame> now) : MapWindows
{
    public SaveQuestion() : this(null!, null!) { }

    protected Texts Texts => texts;

    protected Sheet Line(string text) => Open(8, 5, 18, 4, s => s.Line(text, 1));

    /// <summary>The question in one window, yes and no in a second one; it begins at no.</summary>
    protected async Task<bool> Asks(string question, int across = 18)
    {
        const int yes = 2, no = 3;
        var box = Open(8, 5, across, 4, s => s.Line(question, 1));
        var answers = Open(14, 8, 10, 6, s =>
        {
            float x = s.ColumnFor(Texts.System(yes), Texts.System(no));
            s.Write(Texts.System(yes), x, 1);
            s.Write(Texts.System(no), x, 3);
        });
        int answer = await answers.Choose(new(answers.ColumnFor(Texts.System(yes), Texts.System(no)) - 1, 1, 2), start: 1);
        box.QueueFree();
        answers.QueueFree();
        return answer == 0;
    }

    public async Task Save()
    {
        const int question = 1, saved = 88;
        if (!await Asks(Texts.System(question)))
            return;
        var box = Line(Saves.Write(Saves.InBattle, now()) ? Texts.System(saved) : "저장하지 못했습니다");
        await Button();
        box.QueueFree();
    }
}
