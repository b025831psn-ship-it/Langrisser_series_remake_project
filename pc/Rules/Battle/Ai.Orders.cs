namespace Langrisser.Rules;

/// <summary>What the computer wants to do next. Whoever carries it out (TurnFlow) changes the battle before asking again.</summary>
public abstract record Order(Unit Unit);
/// <summary>The commander begins to act: events may happen now.</summary>
public sealed record BeginOrder(Unit Unit) : Order(Unit);
/// <param name="Follows">A soldier only takes his place near his commander.</param>
public sealed record MoveOrder(Member Member, Cell To, bool Follows = false) : Order(Member.Unit);
public sealed record AttackOrder(Member Member, Member Target) : Order(Member.Unit);
public sealed record SpellOrder(Unit Unit, int Spell, Cell At) : Order(Unit);
public sealed record RestOrder(Unit Unit) : Order(Unit);
