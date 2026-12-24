namespace Langrisser.Rules;

/// <summary>What the scripts keep in memory while a scenario runs.</summary>
public sealed class EventState
{
    /// <summary>Who attacks or casts, and whom (0x0609CD94, 0x0609CDA0).</summary>
    public Member? Acting { get; set; }
    public Member? Target { get; set; }
    /// <summary>The unit that set off the event (0x0609FECC): number 79 in scripts.</summary>
    public Unit? Trigger { get; set; }
    public Phase Phase { get; set; } = Phase.Player;
    /// <summary>During the opening script commanders come alone and magic costs nothing.</summary>
    public bool InOpening { get; set; }
    /// <summary>Which of the scenario's maps is in use.</summary>
    public int Layer { get; set; }
    /// <summary>Where the units stood before the opening script (0x0609FB60); "walk to your place" leads there.</summary>
    public Cell[] StartCells { get; } = new Cell[Battle.UnitCount];
    /// <summary>Places kept by command 34 for 35. It only grows.</summary>
    public List<(int Id, int X, int Y)> KeptCells { get; } = [];
    /// <summary>Return addresses of command 17.</summary>
    public Stack<int> Calls { get; } = new();
    public int Counter { get; set; }
    /// <summary>The voices for the pages of the next text (command 33).</summary>
    public IReadOnlyList<int> Voices { get; set; } = [];
    /// <summary>State of the first eight units before command 56 hid them for a closing scene.</summary>
    public List<(MemberState State, UnitStatus Status)>? Hidden { get; set; }
    /// <summary>What the last walk of a script looked up; only for the original's bug with lost walkers.</summary>
    internal Steps? LastWalk;

    /// <summary>
    /// The cells a scene of an event left in the place where a fight looks for its two cells (0x0609988C, 0x06099890); null = not
    /// touched. Original bug, put right by <see cref="Fixes.CounterAfterScene"/>: whether the attacked can strike back goes by
    /// them, so after a scene between the walk and the blow, or just before the blow, he mostly cannot (0x06023460, 0x06046CB0).
    /// </summary>
    internal Cell? SceneFrom, SceneTo;
    /// <summary>Somebody has searched the map: the hidden places are known. Not in the original.</summary>
    public bool Searched { get; set; }
    /// <summary>The conditions that came true so far.</summary>
    public List<EventCondition> Fired { get; } = [];

    /// <summary>0x06020194: the units are again as they were before the closing scene.</summary>
    public void RestoreHidden(Battle battle)
    {
        for (int i = 0; i < Hidden?.Count; i++)
            (battle.Units[i][0].State, battle.Units[i].Status) = Hidden[i];
        Hidden = null;
    }
}
