namespace Langrisser.Rules;

/// <summary>What the computer wants to do next. Whoever carries it out (TurnFlow) changes the battle before asking again.</summary>
public abstract record Order(Unit Unit);
/// <summary>The commander begins to act: events may happen now.</summary>
public sealed record BeginOrder(Unit Unit) : Order(Unit);
/// <summary>The troops of a unit follow now: the cursor goes to their commander.</summary>
public sealed record TroopsOrder(Unit Unit) : Order(Unit);
/// <param name="Follows">A soldier: the cursor and the view do not go to where he will stand (0x06028670).</param>
public sealed record MoveOrder(Member Member, Cell To, bool Follows = false) : Order(Member.Unit);
/// <param name="MeantFrom">The cell he forgot to walk to, see <see cref="Fixes.AttackWithoutWalking"/>.</param>
public sealed record AttackOrder(Member Member, Member Target, Cell? MeantFrom = null) : Order(Member.Unit);
public sealed record SpellOrder(Unit Unit, int Spell, Cell At) : Order(Unit);
public sealed record RestOrder(Unit Unit) : Order(Unit);
