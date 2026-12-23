using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>0x0603D534: between two scenarios; three places to save in, as often as one likes, and the way on.</summary>
public partial class SaveScreen(SaveData save, Texts texts, GameTables tables) : WholeScreen(BackdropOf(save?.Scenario ?? 1))
{
    public SaveScreen() : this(null!, null!, null!) { }

    const int Places = 3, First = 12, RowsApart = 3;

    readonly TextureRect _pointer = Skin.Picture(Skin.Mark(pointer: true, large: true), new Vector2(40, 80));
    readonly List<Control> _lines = [];
    int _at;
    TaskCompletionSource<int>? _chosen;

    /// <summary>0x0603D4C8: the picture goes with the scenario.</summary>
    static string BackdropOf(int scenario) => scenario switch
    {
        < 0x25 => "02", < 0x38 => "03", < 0x42 => "01", < 0x47 => "04", < 0x49 => "02", < 0x4F => "03", < 0x5D => "00", _ => "05",
    };

    public override void _Ready()
    {
        base._Ready();
        var title = Write(Page, "SAVE", 0, 5, LargeText);
        title.Size = new Vector2(Page.Size.X, title.Size.Y);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        Page.AddChild(_pointer);
        Fill();
    }

    void Fill()
    {
        _lines.ForEach(l => l.QueueFree());
        _lines.Clear();
        for (int i = 0; i <= Places; i++)
        {
            int n = i;
            var line = new Control { Position = new Vector2(4, First + RowsApart * i - .4f) * Tile, Size = new Vector2(32, RowsApart) * Tile };
            line.MouseEntered += () => MoveTo(n);
            line.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && _chosen != null)
                    Decide(n);
            };
            Page.AddChild(line);
            _lines.Add(line);
            if (i == Places)
            {
                Write(line, "다음 시나리오로", 2, .4f, LargeText);
                continue;
            }
            Write(line, $"{i + 1}", 2, .4f, LargeText);
            if (Saves.Read(Saves.FirstBetween + i) is not { } game)
                Write(line, "데이터가 없습니다", 6, .4f, LargeText);
            else
            {
                string chapter = $"{tables.Chapter(game.Save.Scenario)}장 ";
                Write(line, chapter, 6, .4f, LargeText);
                Write(line, $"『{texts.Title(game.Save.Scenario)}』", 6 + Skin.Font.GetStringSize(chapter, fontSize: LargeText).X / Tile, .4f,
                    LargeText, Skin.Yellow);
            }
        }
        MoveTo(_at);
    }

    void MoveTo(int i)
    {
        _at = i;
        _pointer.Position = _lines[i].Position + new Vector2(Tile * .7f, 0);
        _pointer.Size = _pointer.CustomMinimumSize;
    }

    void Decide(int i)
    {
        MoveTo(i);
        Sounds.Effect(Sounds.Decide);
        _chosen?.TrySetResult(i);
    }

    public override void _Input(InputEvent e)
    {
        if (_chosen == null || e is not InputEventKey { Pressed: true } key)
            return;
        int by = key.Keycode switch { Key.Up or Key.W => -1, Key.Down or Key.S => 1, _ => 0 };
        if (by != 0)
        {
            Sounds.Effect(Sounds.Choose);
            MoveTo((_at + by + _lines.Count) % _lines.Count);
        }
        else if (Pace.IsConfirm(e))
            Decide(_at);
        else
            return;
        GetViewport().SetInputAsHandled();
    }

    public async Task Run()
    {
        Sounds.Music(Sounds.MusicSettled);
        await Lighten(2);
        while (true)
        {
            _chosen = new();
            int answer = Pace.Skipping ? Places : await _chosen.Task;
            _chosen = null;
            if (answer == Places)
                break;
            var box = Window(11, 20, 18, 4);
            var label = Skin.Label(texts.System(137), null, 48);
            label.VerticalAlignment = VerticalAlignment.Center;
            box.AddChild(label);
            await Pictures(2);
            label.Text = Saves.Write(Saves.FirstBetween + answer, SavedGame.Of(save, DateTime.Now)) ? texts.System(88) : "저장하지 못했습니다.";
            var reader = new Reader { AlsoCancel = true };
            AddChild(reader);
            await reader.Done;
            Sounds.Effect(Sounds.Decide);
            reader.QueueFree();
            box.QueueFree();
            Fill();
        }
        await Darken(2);
    }
}
