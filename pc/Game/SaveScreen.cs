using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Three numbered places and one more line on a picture: what the screens for saving and loading have in common.</summary>
public abstract partial class SlotScreen(int scenario, Texts texts, GameTables tables) : WholeScreen(BackdropOf(scenario))
{
    protected const int RowsApart = 3, Numbers = 6, Titles = 10, Ends = 36;

    /// <summary>What stands in a line of the screen: a saved game's place with its number, or only words.</summary>
    protected readonly record struct Slot(int Place, int Number, float Row, string? Words = null);

    readonly TextureRect _pointer = Skin.Picture(Skin.Mark(pointer: true, large: true), new Vector2(Tile, 2 * Tile));
    readonly List<Control> _lines = [];
    TaskCompletionSource<int>? _chosen;
    protected int At { get; private set; }
    protected Texts Texts => texts;

    /// <summary>0x0603D4C8: the picture goes with the scenario.</summary>
    protected static string BackdropOf(int scenario) => scenario switch
    {
        < 0x25 => "02", < 0x38 => "03", < 0x42 => "01", < 0x47 => "04", < 0x49 => "02", < 0x4F => "03", < 0x5D => "00", _ => "05",
    };

    protected abstract IReadOnlyList<Slot> Slots { get; }
    /// <summary>The word above, in the original's own letters.</summary>
    protected abstract int Heading { get; }

    /// <summary>One of the serif letters of 0x0603E308.</summary>
    static TextureRect Letters(int x, int y, int wide) => new()
    {
        Texture = new AtlasTexture { Atlas = Assets.Texture("screen/save_letters.png"), Region = new Rect2(x, y, wide, 16) },
        Size = new Vector2(wide, 16) * Dot, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, TextureFilter = TextureFilterEnum.Nearest,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    public override void _Ready()
    {
        base._Ready();
        var heading = Letters(0, 16 * Heading, 64);
        heading.Position = new Vector2(16, 5) * Tile;
        Page.AddChild(heading);
        Page.AddChild(_pointer);
        At = Math.Max(0, Slots.ToList().FindIndex(s => s.Place == Saves.InBattle && Saves.Read(s.Place) != null));
        Fill();
    }

    protected void Fill()
    {
        _lines.ForEach(l => l.QueueFree());
        _lines.Clear();
        int size = Slots.Min(FittingSize);
        foreach (var slot in Slots)
        {
            int n = _lines.Count;
            var line = new Control { Position = new Vector2(4, slot.Row - .5f) * Tile, Size = new Vector2(32, RowsApart) * Tile };
            line.MouseEntered += () => MoveTo(n);
            line.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && _chosen != null)
                    Decide(n);
            };
            Page.AddChild(line);
            _lines.Add(line);
            const float inset = .5f;
            float middle = inset + 1 - size / 2f / Tile;
            if (slot.Words != null)
            {
                Write(line, slot.Words, Numbers - 4, middle, size);
                continue;
            }
            if (slot.Number > 0)
            {
                var number = Letters(16 * (slot.Number - 1), 32, 16);
                number.Position = new Vector2(Numbers - 4, inset) * Tile;
                line.AddChild(number);
            }
            var game = Saves.Read(slot.Place);
            float x = Column(slot, game) - 4;
            foreach (var (text, colour) in Saves.Describe(slot.Place, game, texts, tables))
            {
                Write(line, text, x, middle, size, colour);
                x += Skin.Font.GetStringSize(text, fontSize: size).X / Tile;
            }
        }
        MoveTo(At);
    }

    static int Column(Slot slot, SavedGame? game) => slot.Number > 0 || game == null ? Titles : Numbers;

    /// <summary>The size at which a line ends before the picture's frame; Korean titles are longer than the original's. All lines take the smallest.</summary>
    int FittingSize(Slot slot)
    {
        if (slot.Words != null)
            return LargeText;
        var game = Saves.Read(slot.Place);
        return Skin.Fitting(string.Concat(Saves.Describe(slot.Place, game, texts, tables).Select(t => t.Text)), (Ends - Column(slot, game)) * Tile, LargeText);
    }

    protected virtual void MoveTo(int i)
    {
        At = i;
        _pointer.Position = _lines[i].Position + new Vector2(1, .5f) * Tile;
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
        if (_chosen is not { Task.IsCompleted: false })
            return;
        if (MayCancel && Pace.IsCancel(e))
        {
            Sounds.Effect(Sounds.Cancel);
            _chosen.TrySetResult(-1);
        }
        else if (e is not InputEventKey { Pressed: true } key)
            return;
        else if (key.Keycode switch { Key.Up or Key.W => -1, Key.Down or Key.S => 1, _ => 0 } is not 0 and var by)
        {
            Sounds.Effect(Sounds.Choose);
            MoveTo((At + by + _lines.Count) % _lines.Count);
        }
        else if (Pace.IsConfirm(e))
            Decide(At);
        else
            return;
        GetViewport().SetInputAsHandled();
    }

    protected virtual bool MayCancel => false;

    /// <summary>The line; -1 for going back.</summary>
    protected async Task<int> Choose()
    {
        _chosen = new();
        int answer = await _chosen.Task;
        _chosen = null;
        return answer;
    }

    protected (PanelContainer Box, Label Text) Notice(int row, string text)
    {
        var box = Window(11, row, 18, 4);
        var label = Skin.Label(text, null, Skin.Fitting(text, 16 * Tile, LargeText));
        (label.HorizontalAlignment, label.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        box.AddChild(label);
        return (box, label);
    }
}

/// <summary>0x0603D534: between two scenarios; three places to save in, as often as one likes, and the way on.</summary>
public partial class SaveScreen(SaveData save, Texts texts, GameTables tables) : SlotScreen(save?.Scenario ?? 1, texts, tables)
{
    public SaveScreen() : this(null!, null!, null!) { }

    protected override int Heading => 0;
    protected override IReadOnlyList<Slot> Slots { get; } =
        [.. Enumerable.Range(0, Saves.Between).Select(i => new Slot(Saves.FirstBetween + i, i + 1, 12 + RowsApart * i)), new(0, 0, 21, "다음 시나리오로")];

    public async Task Run()
    {
        const int saving = 137, saved = 88;
        Sounds.Music(Sounds.MusicSettled);
        await Lighten(2);
        while (true)
        {
            int answer = Pace.Skipping ? Saves.Between : await Choose();
            if (answer == Saves.Between)
                break;
            var (box, label) = Notice(20, Texts.System(saving));
            await Pictures(2);
            label.Text = Saves.Write(Saves.FirstBetween + answer, SavedGame.Of(save, DateTime.Now, tables.Edition)) ? Texts.System(saved) : "저장하지 못했습니다.";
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

/// <summary>
/// 0x0603D9B4: from the title; first the game that was left in a battle, then the three places. Above them is the turn's
/// beginning, which only this version saves by itself.
/// </summary>
public partial class LoadScreen(Texts texts, GameTables tables) : SlotScreen(1, texts, tables)
{
    public LoadScreen() : this(null!, null!) { }

    protected override int Heading => 1;
    protected override bool MayCancel => true;
    protected override IReadOnlyList<Slot> Slots { get; } =
    [
        .. Saves.Read(Saves.Automatic) != null ? new Slot[] { new(Saves.Automatic, 0, 9) } : [],
        new(Saves.InBattle, 0, 12),
        .. Enumerable.Range(0, Saves.Between).Select(i => new Slot(Saves.FirstBetween + i, i + 1, 15 + RowsApart * i)),
    ];

    protected override void MoveTo(int i)
    {
        base.MoveTo(i);
        if (Saves.Read(Slots[i].Place) is { } game)
            Backdrop = BackdropOf(game.Save.Scenario);
    }

    /// <summary>Null if the player goes back to the title.</summary>
    public async Task<SavedGame?> Run()
    {
        const int loading = 138;
        await Lighten(2);
        SavedGame? game = null;
        while (game == null && await Choose() is >= 0 and var answer)
            if (Saves.Read(Slots[answer].Place) is { } there && Main.Playable(there.Save.Scenario))
                game = there;
        if (game != null)
        {
            Notice(23, Texts.System(loading));
            await Pictures(18);
        }
        await Darken(2);
        return game;
    }
}
