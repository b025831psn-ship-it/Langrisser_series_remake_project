namespace Langrisser.Rules;

/// <summary>
/// Something the player should see, hear or answer. Rules that take time are iterators: they change the <see cref="Battle"/>
/// and yield one of these each time the screen has something to do. When a record arrives the battle is already in the state
/// after it, except for a <see cref="Question"/>, whose answer decides what happens next.
/// The rules never wait for anything: a consumer may skip every record that is not a question.
/// Durations are in frames of 1/60 second.
/// </summary>
public abstract record Show;

/// <summary>The rules cannot go on without an answer: set it before asking for the next record.</summary>
public abstract record Question : Show
{
    int? _answer;
    /// <summary>What was chosen, counted from 0.</summary>
    public int Answer
    {
        get => _answer ?? throw new InvalidOperationException($"{GetType().Name} needs an answer before the script can go on");
        set => _answer = value;
    }
    public bool Answered => _answer != null;
}

// --- talking

/// <summary>Colour of the window: friend led by the computer or not, by the side of the speaker.</summary>
public enum SpeakerColour { Player = 0, Friend = 1, Enemy = 2 }

/// <summary>Who talks.</summary>
/// <param name="Unit">Null for the narrator and for people who are not among the twenty units.</param>
/// <param name="Id">Number of the speaker for the name (<see cref="ScenarioFile.NameLine"/>), 0 for the narrator.</param>
/// <param name="Face">Portrait in FACE.DAT, 0 for none.</param>
/// <param name="At">Where the speaker stands, if the map should show him; the camera goes there.</param>
public sealed record Speaker(Unit? Unit, int Id, int Face, SpeakerColour Colour, Cell? At);

/// <summary>One text (command 02).</summary>
/// <param name="Text">
/// Number of the line in text block 5 of the scenario, counted from 1. In the translation files (scenarioNN.csv) it is the
/// row with block "dialogue" and index = Text - 1.
/// </param>
/// <param name="Voices">Voice for each page of the text, -1 for none. Numbers of the ADPCM files: folder n / 200, file n % 200.</param>
public sealed record Say(Speaker Speaker, int Text, IReadOnlyList<int> Voices) : Show;

/// <summary>Yes (0) or no (1), after a text (command 1D); there is no way to cancel.</summary>
public sealed record AskYesNo(Speaker Speaker, int Text, IReadOnlyList<int> Voices) : Question;

/// <summary>One of three lines (command 43); the numbers count as in <see cref="Say.Text"/>.</summary>
public sealed record AskOfThree(Speaker Speaker, IReadOnlyList<int> Texts) : Question;

// --- units

/// <summary>A unit comes onto the map: all of it, the commander alone (command 36) or his troops around him (1E).</summary>
public sealed record Appear(Unit Unit, IReadOnlyList<Member> Members) : Show;
/// <summary>A unit leaves the map. Fell is true when it was defeated and false when it may come back.</summary>
public sealed record Vanish(Unit Unit, bool Fell) : Show;
/// <summary>The commander walks (command 3F).</summary>
/// <param name="Way">
/// The cells he steps on, To included. Empty if To is more than one step beyond what he can walk in one turn: then the
/// original simply sets him down there.
/// </param>
public sealed record Walk(Member Member, Cell From, Cell To, IReadOnlyList<Cell> Way) : Show;
public sealed record Turn(Unit Unit, Facing Facing) : Show;
/// <summary>Magic that carries somebody away, elsewhere or here (command 26); any other kind only looks like it.</summary>
public sealed record Teleport(Unit Caster, Unit Target, TeleportKind Kind) : Show;
public enum TeleportKind { Vanish = 0, Move = 1, Appear = 2 }
/// <summary>Defeated figures are taken off the map.</summary>
public sealed record Fall(IReadOnlyList<Member> Members) : Show;
/// <summary>A hero who fell to a vampire lord rises again on his side.</summary>
public sealed record RiseAsVampire(Unit Unit) : Show;
/// <summary>A petrified figure lives again (Langrisser I, command 56); the cursor goes to each.</summary>
public sealed record Freed(Member Member) : Show;
/// <summary>Units were changed or hidden without any effect of their own: draw all of them from the battle again.</summary>
public sealed record RedrawUnits : Show;

/// <summary>A spell that really does damage, cast by a script; the damage is already done.</summary>
public sealed record EventSpell(Unit Caster, int Spell, Cell Target, IReadOnlyList<Member> Hit) : Show;

/// <summary>
/// A real fight between two commanders (command 51). The fight engine works out the result; the script writes it into the
/// units and gives the experience, so the engine must change neither.
/// </summary>
public sealed record EventFight(Member Attacker, Member Defender) : Show
{
    (int Attacker, int Defender)? _hp;
    /// <summary>HP of both after the fight.</summary>
    public (int Attacker, int Defender) HpAfter
    {
        get => _hp ?? throw new InvalidOperationException("the fight needs a result before the script can go on");
        set => _hp = value;
    }
}

// --- map and screen

/// <summary>Moves the view at once.</summary>
public sealed record Camera(Cell To) : Show;
/// <summary>Moves the cursor; the view goes along if it follows (see <see cref="CursorFollow"/>).</summary>
public sealed record MoveCursor(Cell To) : Show;
public sealed record HideCursor(bool Hidden) : Show;
/// <summary>Whether the view follows later cursor moves (command 3D). If not, moves to cells outside it are not shown.</summary>
public sealed record CursorFollow(bool Follows) : Show;
/// <summary>To or from black within 8 x Speed frames (0x06012CC0, 0x06012D70). Going dark also closes the story window.</summary>
public sealed record Fade(bool ToBlack, int Speed) : Show;
/// <summary>The screen turns white for some frames, or back to its colours.</summary>
public sealed record WhiteScreen(bool On, int Frames) : Show;
/// <summary>Three colours of the screen's layers are changed by these amounts in six steps, darker or brighter; 0 for the first puts them back (Langrisser I, commands 41 and 42).</summary>
public sealed record Tint(bool Darker, int A, int B, int C) : Show;
/// <summary>Darkens one layer of the screen, or puts it back (command 42).</summary>
public sealed record DimLayer(bool On) : Show;
public sealed record ShakeScreen : Show;
/// <summary>Lets some time pass; a voice that is still speaking stops.</summary>
public sealed record Wait(int Frames) : Show;
/// <summary>Another map is in <see cref="Battle.Ground"/> (command 47).</summary>
/// <param name="Map">Number of the map for its colours.</param>
/// <param name="Layer">Which of the scenario's maps: <see cref="ScenarioFile.Map"/>.</param>
public sealed record ChangeMap(int Map, int Layer) : Show;
/// <summary>The colours of another map (command 50).</summary>
public sealed record ChangeColours(int Map) : Show;
/// <summary>Some cells of <see cref="Battle.Ground"/> look different now.</summary>
public sealed record ChangeTiles(IReadOnlyList<Cell> Cells) : Show;

// --- sound, movies, windows

public sealed record Sound(int Number) : Show;
/// <summary>The music of a side's phase changed. Now: it is that phase, so the new piece starts at once.</summary>
public sealed record Music(bool ForPlayer, int Number, bool Now) : Show;
/// <summary>A voice without a text (command 3C).</summary>
public sealed record Voice(int Number, bool WaitForEnd) : Show;
public sealed record Movie(int Number) : Show;
/// <summary>Six lines of text block 6 from this one on, with the number of turns needed so far (command 52).</summary>
public sealed record StoryWindow(int FirstText, int TotalTurns) : Show;
/// <summary>The picture of the goddess before the first questions (command 48).</summary>
public sealed record GoddessScreen : Show;

// --- what was gained

/// <param name="From">The defeated enemy who carried it.</param>
public sealed record ItemGained(int Item, Unit From) : Show;
public sealed record ItemEquipped(Unit Unit, int Item) : Show;
public sealed record MoneyGained(int Amount) : Show;
/// <summary>A value of a unit was raised by a script (command 40). Field is its place in the 104 byte record.</summary>
public sealed record ValueRaised(Unit Unit, int Field, int By) : Show;
/// <summary>One level more; Spells are the numbers of newly learned ones.</summary>
public sealed record LevelUp(Unit Unit, int At, int Df, int Mp, IReadOnlyList<int> Spells) : Show;
/// <summary>At level 10. It cannot be refused, and there may be only one class to choose from (Answer is 0 already).</summary>
public sealed record AskClass(Unit Unit, IReadOnlyList<int> Classes) : Question;
public sealed record ClassChanged(Unit Unit, int Class) : Show;

/// <summary>The bag is full: what shall go? Answer is a row.</summary>
/// <param name="Item">The new item.</param>
/// <param name="Rows">Places in the bag (0 to 39), or -1 for the new item.</param>
public sealed record AskDiscard(int Item, IReadOnlyList<int> Rows) : Question;

// --- not in the original

/// <summary>A search has shown these hidden places.</summary>
public sealed record PlacesFound(Member By, IReadOnlyList<Cell> Places) : Show;

// --- the end

/// <summary>"Scenario clear" (command 4F), before the experience for it.</summary>
public sealed record ClearBanner : Show;
/// <summary>The scenario is won. Next is the number of the next one, or of the ending after the last chapter (80 to 94).</summary>
public sealed record Cleared(int Next) : Show;
public sealed record GameOver : Show;

public static class Shows
{
    /// <summary>
    /// Runs rules without showing anything. An iterator does nothing until somebody goes through it, so call this where the
    /// records are not wanted. Questions go to `answer`.
    /// </summary>
    public static void Run(this IEnumerable<Show> rules, Action<Show>? answer = null)
    {
        foreach (var show in rules)
            answer?.Invoke(show);
    }
}
