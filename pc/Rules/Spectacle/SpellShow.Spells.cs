namespace Langrisser.Rules;

/// <summary>The course of every spell. Numbers of sounds are the original's.</summary>
public sealed partial class SpellShow
{
    const int HealArea = 1, UndeadArea = 4;

    IEnumerable<Wait> ScriptOf(int spell) => spell switch
    {
        Spells.MagicArrow => MagicArrow(),
        Spells.Thunder => Thunder(),
        Spells.Fireball => Fireball(),
        Spells.TurnUndead => TurnUndead(),
        Spells.Heal1 => HealBurst().Concat(SparkleInArea()),
        Spells.Heal2 => GatherLight(49).Concat(HealBurst()).Concat(SparkleInArea()),
        Spells.ForceHeal1 => ForceHeal(),
        Spells.ForceHeal2 => GatherLight(49).Concat(ForceHeal()),
        Spells.Again => GatherLight(46).Concat(ForceHeal()),
        Spells.Protection1 or Spells.Protection2 => RingAndGlow(41, 31),
        Spells.Attack1 or Spells.Attack2 => RingAndGlow(41, 37),
        Spells.Resist or Spells.Quick => RingAndGlow(32, null),
        Spells.Charm => Charm(),
        Spells.Blast => Blast(),
        Spells.Meteor => Meteor(),
        Spells.Blizzard => Blizzard(),
        Spells.Tornado => Tornado(),
        Spells.Earthquake => Earthquake(),
        Spells.Sleep => Sleep(),
        Spells.Mute => Mute(),
        Spells.Zone => Zone(),
        Spells.Decline => Decline(),
        Vanish => TeleportAway(),
        Appear => TeleportHere(),
        Summon => RiseMonster(),
        Petrify => TurnToStone(),
        _ => [],
    };

    /// <summary>0x06043E2C.</summary>
    IEnumerable<Wait> Finish()
    {
        yield return AllGone;
        yield return Frames(4);
        AreaShown = false;
        _tint = default;
    }

    /// <summary>0x06043DFC: the screen turns white and back again.</summary>
    IEnumerable<Wait> FlashWhite()
    {
        const int steps = 16;
        for (int i = 0; i <= steps; i++)
        {
            _white = 255 * i / steps;
            yield return Frames(2);
        }
        yield return Frames(0x16);
        for (int i = 0; i <= steps; i++)
        {
            _white = 255 - 255 * i / steps;
            yield return Frames(2);
        }
    }

    /// <summary>0x06044504.</summary>
    void Explode(int size, Spot off = default)
    {
        int width = size * CellSize - 2;
        for (int i = 0; i < 6; i++)
        {
            int delay = _rng.Next(30);
            Add(new Puff(MiddleOf(_at) + off, i * 60, _rng.Next(width) + 2, delay, _at));
        }
        Sound(20);
    }

    /// <summary>0x06044A54: eight lights dart about the caster and then hit the target one after the other.</summary>
    IEnumerable<Wait> MagicArrow()
    {
        const int trail = 4;
        var points = new int[32];
        for (int i = 0; i < points.Length; i++)
            do
                points[i] = _rng.Next(8);
            while (i > 0 && points[i] == points[i - 1]);
        Begin();
        for (int k = 0; k < 8; k++)
        {
            ArrowLight? before = null;
            for (int i = 0; i < trail; i++)
                before = Add(new ArrowLight(this, points, k, i, before));
        }
        yield return AllGone;
        Begin();
        Explode(1);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06044DB4: a bolt for everybody of the unit, ten pictures apart.</summary>
    IEnumerable<Wait> Thunder()
    {
        foreach (var w in FlashWhite())
            yield return w;
        Sound(39);
        Begin();
        foreach (var m in TargetMembers)
            Add(new Bolt(MiddleOf(CellOf(m)), m.Index * 10, CellOf(m)));
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06044F24.</summary>
    IEnumerable<Wait> Fireball()
    {
        const int balls = 8, radius = 32;
        Sound(48);
        Begin();
        var middle = MiddleOf(From) - new Spot(8, 8);
        var all = Enumerable.Range(0, balls).Select(i => Add(new FireBall(middle, i * 45, radius, middle + Way(i * 45, radius)))).ToList();
        foreach (var ball in all)
        {
            Moving before = ball;
            for (int i = 1; i <= 3; i++)
                before = Add(new Follower(before, ball.Place, 4 * i));
        }
        yield return AllGone;
        AreaShown = true;
        Begin();
        Explode(3);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x0604560C.</summary>
    IEnumerable<Wait> TurnUndead()
    {
        Sound(43);
        foreach (var w in FlashWhite())
            yield return w;
        Begin();
        foreach (var m in InArea(UndeadArea, friends: false).Where(m => !m.IsCommander && _t.TroopType(m.Class) is 13 or 14))
        {
            Add(new Film(MiddleOf(CellOf(m)) - new Spot(8, 8), 6, 5, 8, 8, CellOf(m)));
            Hint(HintKind.Banished, MiddleOf(CellOf(m)), CellOf(m));
            Gone.Add(m);
        }
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>The first part of 0x06045978: four rings of twelve sparks fly apart, each slower than the one before.</summary>
    IEnumerable<Wait> HealBurst()
    {
        Begin();
        for (int ring = 0; ring < 4; ring++)
            for (int i = 0; i < 12; i++)
                Add(new BurstSpark(MiddleOf(_at) - new Spot(4, 4), i * 30, 4 - ring, _at));
        yield return AllGone;
    }

    /// <summary>0x06045884.</summary>
    IEnumerable<Wait> SparkleInArea() => Sparkle(InArea(HealArea, friends: true));

    IEnumerable<Wait> Sparkle(IEnumerable<Member> members)
    {
        yield return AllGone;
        Begin();
        foreach (var m in members)
        {
            Add(new Film(MiddleOf(CellOf(m)) - new Spot(12, 8), 7, 9, 8, 8, CellOf(m)));
            Hint(HintKind.Heals, MiddleOf(CellOf(m)), CellOf(m));
        }
        Sound(40);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06045C64: a turning light flies to everybody of the unit.</summary>
    IEnumerable<Wait> ForceHeal()
    {
        Begin();
        var middle = MiddleOf(_at) - new Spot(6, 4);
        foreach (var m in TargetMembers)
        {
            var goal = MiddleOf(CellOf(m));
            Add(new TurningLight(middle, Direction(middle, goal), Distance(middle, goal)));
        }
        Sound(44);
        foreach (var w in Sparkle(TargetMembers))
            yield return w;
    }

    /// <summary>The first part of 0x06045A34 and 0x06045DB0: sparks run inwards on spirals.</summary>
    IEnumerable<Wait> GatherLight(int sound)
    {
        Begin();
        for (int i = 0; i < 24; i++)
            Add(new SpiralIn(MiddleOf(_at) - new Spot(4, 4), i * 15, i % 3 + 1, _at));
        Sound(sound);
        yield return AllGone;
    }

    /// <summary>0x06046054: four signs circle in from far away, then everybody of the unit lights up.</summary>
    IEnumerable<Wait> RingAndGlow(int ringSound, int? glowSound)
    {
        Begin();
        for (int i = 0; i < 4; i++)
            Add(new RingSign(MiddleOf(_at) - new Spot(8, 8), i * 90, ringSound, _at));
        yield return AllGone;
        if (glowSound is { } s)
            Sound(s);
        Begin();
        foreach (var m in TargetMembers)
        {
            Add(new Glow(MiddleOf(CellOf(m)) - new Spot(8, 6), CellOf(m)));
            Hint(HintKind.TakesHold, MiddleOf(CellOf(m)), CellOf(m));
        }
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06046754: hearts run outwards from the caster, then the unit is charmed.</summary>
    IEnumerable<Wait> Charm()
    {
        Begin();
        for (int i = 0; i < 24; i++)
            Add(new SpiralOut(MiddleOf(From) - new Spot(8, 6), i * 15, i % 3 + 1, 0, 49, From));
        yield return AllGone;
        Begin();
        foreach (var m in TargetMembers)
        {
            Add(new Film(MiddleOf(CellOf(m)) - new Spot(8, 6), 0, 5, 12, 6, CellOf(m)));
            Hint(HintKind.TakesHold, MiddleOf(CellOf(m)), CellOf(m));
        }
        Sound(12);
        foreach (var w in Finish())
            yield return w;
    }
}
