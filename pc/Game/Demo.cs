using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// Seven fights that show which troops beat which, for who waits on the title (0x06042FA0). They are fought by the real
/// rules with real chance, but unlike in the game nobody gets anything for the kind of the other's troops or for the ground.
/// </summary>
public partial class Demo : ColorRect
{
    const int Pairs = 0x06075398, PairSize = 8, Count = 7, Hp = 10, Soldier = 1;
    /// <summary>The words lie in the file that the title has loaded, one before the opening of scenario 1.</summary>
    const int CaptionFile = 101;

    readonly TaskCompletionSource _broken = new();

    /// <summary>Returns whether the player broke it off. The title's music goes on.</summary>
    public static async Task<bool> Play(Control over, GameTables tables)
    {
        var demo = new Demo { Color = Colors.Black };
        demo.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        over.AddChild(demo);
        var show = demo.ShowAll(tables);
        bool broken = await Task.WhenAny(show, demo._broken.Task) != show;
        if (broken)
            await Movies.Fade(demo, toBlack: true, speed: 1);
        else
            await show;
        demo.QueueFree();
        return broken;
    }

    async Task ShowAll(GameTables tables)
    {
        var texts = new Texts(tables, CaptionFile);
        var screen = new FightScreen(tables, new Figures(tables), texts);
        AddChild(screen);
        var rng = new Rng((int)(Time.GetTicksUsec() & 0xFFFF));
        for (int i = 0; i < Count && !_broken.Task.IsCompleted; i++)
        {
            int at = Pairs + PairSize * i;
            var (left, right, terrain) = (tables.U16(at), tables.U16(at + 2), tables.U16(at + 4));
            // 0x06042EE4: everybody at level 1 and with 10 HP; the number of expected hits stays 0
            FightSide Side(int own, int other) => new(own, Troop: true, Hp, Hit: 10 * Math.Max(1, tables.ClassAt(own) - tables.ClassDf(other)), Base: 100,
                Strikes: Hp, Expected: 0);
            var fight = new Fight(tables, Side(left, right), Side(right, left), 1, (terrain, terrain), rng, fixes: Fixes.Of(Fixes.SleepingFlyer, Fixes.LaserAgainstLaser));
            await screen.Play(new FightScene(Figure(left), Figure(right), fight), null, story: true, caption: texts.Line("objectives", i + 1));
        }
    }

    static Member Figure(int cls)
    {
        var m = new Unit()[Soldier];
        (m.Class, m.Hp) = (cls, Hp);
        return m;
    }

    /// <summary>0x06010690: the start button or one of the two that choose; not the one that goes back.</summary>
    public override void _Input(InputEvent e)
    {
        if (!Pace.IsConfirm(e) && e is not InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false })
            return;
        GetViewport().SetInputAsHandled();
        _broken.TrySetResult();
    }
}
