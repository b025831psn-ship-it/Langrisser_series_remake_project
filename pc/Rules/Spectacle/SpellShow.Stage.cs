namespace Langrisser.Rules;

/// <summary>What the caster does on the stage of a fight before the spell is seen on the map (the table at 0x06075790).</summary>
public sealed partial class SpellShow
{
    static readonly (int, int, int) Blue = (-24, -24, 96), Red = (96, -24, -24);

    IEnumerable<Wait> StageScriptOf(int spell) => spell switch
    {
        Spells.Thunder => StageThunder(Blue),
        Spells.Fireball => StageThunder(Red),
        Spells.TurnUndead => StageUndead(),
        Spells.Heal1 or Spells.Heal2 or Spells.ForceHeal1 or Spells.ForceHeal2 => StageRays(30, null, 47),
        Spells.Charm => StageCharm(),
        Spells.Protection1 or Spells.Protection2 => StageRing(41),
        Spells.Attack1 or Spells.Attack2 => StageRing(37),
        Spells.Blast or Petrify => StageBlast(),            // Petrify: 0x06045D80 of Langrisser I
        Spells.Meteor => StageMeteor(),
        Spells.Blizzard => StageBlizzard(),
        Spells.Tornado => StageTornado(),
        Spells.Earthquake => StageEarthquake(),
        Spells.Sleep => StageCharm(changes: true),
        Spells.Zone => StageThunder(Blue),
        Spells.Teleport => StageTeleport(),
        Spells.Decline or Summon => StageDecline(),
        Spells.Mute or Spells.Resist or Spells.Quick => StageRing(51),
        Spells.Again => StageHourglass(),
        _ => [],                                            // the magic arrow has its bolts instead
    };

    /// <summary>0x06047080, 0x060470D4 and 0x06046F64.</summary>
    IEnumerable<Wait> StageThunder((int, int, int) tint)
    {
        Sound(34);
        _tint = tint;
        yield return Frames(0x20);
        Begin();
        for (int i = 0; i < 24; i++)
            Add(new RisingSpark(_stage - new Spot(4, 8) + Way(i * 45 % 360, 16), i));
        yield return Frames(0x34);
        Sound(30);
        yield return Frames(0xC);
        Add(new Bolt(_stage - new Spot(0, 8), 0, null));
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x060474B4.</summary>
    IEnumerable<Wait> StageUndead()
    {
        Begin();
        _tint = Blue;
        foreach (int speed in new[] { -8, 8 })
            for (int i = 0; i < 8; i++)
                Add(new SideLight(_stage - new Spot(16, 16), speed, 8 * i));
        yield return AllGone;
        foreach (var w in FlashWhite().Concat(Finish()))
            yield return w;
    }

    /// <summary>0x0604782C.</summary>
    IEnumerable<Wait> StageRays(int tile, int? raySound, int? firstSound, bool changes = false)
    {
        Begin();
        if (firstSound is { } s)
            Sound(s);
        for (int i = 0; i < 24; i++)
            Add(new SpiralOut(_stage - new Spot(8, 6), i * 7, i % 3 + 1, tile, raySound, turns: raySound == null, changes: changes));
        foreach (var w in Finish())
            yield return w;
    }

    IEnumerable<Wait> StageCharm(bool changes = false)
    {
        Sound(34);
        foreach (var w in FlashWhite())
            yield return w;
        foreach (var w in StageRays(0, 49, null, changes))
            yield return w;
    }

    /// <summary>0x06047660: four signs fly apart.</summary>
    IEnumerable<Wait> StageRing(int sound)
    {
        Begin();
        for (int i = 0; i < 4; i++)
            Add(new SignOut(_stage - new Spot(16, 16), i * 45 + 22, sound));
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06047924.</summary>
    IEnumerable<Wait> StageHourglass()
    {
        Sound(45);
        Begin();
        Add(new Hourglass(_stage + new Spot(-64, -32)));
        Add(new Hourglass(_stage + new Spot(32, -32)));
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06046E84: light gathers around him and shoots to the right.</summary>
    IEnumerable<Wait> StageBlast()
    {
        const int gathers = 0x78, shoots = 0x4B;
        Begin();
        Sound(34);
        var p = _stage - new Spot(8, 18);
        Add(new Loop(p + new Spot(20, 16), 10, 6, gathers, 1, 4));
        Add(new Loop(p + new Spot(16, 16), 11, 4, gathers, 1, 4));
        yield return AllGone;
        Add(new Loop(p + new Spot(124, 16), 12, 5, shoots, 3, 16));
        Sound(42);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x0604714C.</summary>
    IEnumerable<Wait> StageMeteor()
    {
        Sound(34);
        _tint = (-24, -24, -24);
        Begin();
        foreach (int start in new[] { 0, 9 })
            Add(new Orbit(_stage - new Spot(16, 6), start, 0x44, true, null));
        yield return AllGone;
        foreach (var w in FlashWhite().Concat(Finish()))
            yield return w;
    }

    /// <summary>0x06047238.</summary>
    IEnumerable<Wait> StageBlizzard()
    {
        Begin();
        for (int i = 0; i < 24; i++)
            Add(new Shard(_stage - new Spot(8, 24) + Way(i * 45 % 360, 32), 3 * i));
        Sound(13);
        _tint = Blue;
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06047398: the whirl stands around him, then goes to both sides.</summary>
    IEnumerable<Wait> StageTornado()
    {
        Begin();
        (_sway, _whirlOver) = (default, false);
        var p = _stage + new Spot(-32, 16);
        AddWhirl(p, 0, null);
        Sound(34);
        yield return Frames(0x78);
        Sound(36);
        _whirlOver = true;
        yield return Frames(2);
        _whirlOver = false;
        AddWhirl(p, 8, null);
        AddWhirl(p, -8, null);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x0604753C.</summary>
    IEnumerable<Wait> StageEarthquake()
    {
        Begin();
        foreach (int x in new[] { -32, 40 })
            Add(new Bolt(_stage + new Spot(x, -8), 20, null));
        Sound(23);
        yield return Frames(0x3E);
        Add(new Quake());
        Sound(38);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06047748: lights go one behind the other to whoever is sent, or stay with the caster if it is his own unit.</summary>
    IEnumerable<Wait> StageTeleport()
    {
        Begin();
        var start = _stage - new Spot(4, 6);
        for (int i = 0; i < 6; i++)
            Add(new Streak(start, _goal ?? start, 8 * i));
        Sound(50);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x060479F8: a sign appears, then its images flow away to both sides.</summary>
    IEnumerable<Wait> StageDecline()
    {
        Begin();
        var p = _stage - new Spot(16, 10);
        Add(new Image(p, 0, 0, 30, ImageMode.Solid, null));
        yield return AllGone;
        Sound(50);
        int each = _rides ? 3 : 4, age = 0;
        foreach (int speed in new[] { -4, 4 })
            for (int i = 0; i < each; i++)
                Add(new Image(p, speed, age++, 8 * i, ImageMode.Flowing, null));
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06049FD0, 0x0604A030 and 0x0604A078: pictures over and over, counted backwards.</summary>
    sealed class Loop(Spot place, int film, int frames, int time, int speed, int slowness) : Particle
    {
        int _left = time;

        public override bool Step(SpellShow show)
        {
            show.DrawFilm(place, film, _left / slowness % frames, null);
            _left -= speed;
            return speed == 1 ? _left > 0 : _left >= 0;
        }
    }

    /// <summary>0x06048D2C.</summary>
    sealed class Shard(Spot place, int delay) : Particle
    {
        const int Tile = 24, Stays = 16, Top = -32;
        Spot _place = place;
        int _delay = delay;

        public override bool Step(SpellShow show)
        {
            if (_delay < Stays)
                show.Draw(_place, 16, 32, Tile, flipY: true);
            if (_delay > 0)
            {
                if (--_delay == 0)
                    show.Sound(8);
                return true;
            }
            _place -= new Spot(0, 8);
            return _place.Y >= Top;
        }
    }

    /// <summary>0x06049A20.</summary>
    sealed class Streak(Spot place, Spot goal, int delay) : Particle
    {
        Spot _place = place;
        int _delay = delay, _age;

        public override bool Step(SpellShow show)
        {
            if (_delay > 0)
            {
                _delay--;
                return true;
            }
            _age++;
            show.DrawFilm(_place, 8, _age / 2 % 6, null);
            _place = new(_place.X < goal.X ? _place.X + 4 : goal.X, _place.Y < goal.Y ? Math.Min(_place.Y + 2, goal.Y) : Math.Max(_place.Y - 2, goal.Y));
            return _age < 72;
        }
    }

    /// <summary>0x06048730.</summary>
    sealed class RisingSpark(Spot place, int delay) : Particle
    {
        const int FirstTile = 56, Tiles = 6, Stays = 16, Top = -8;
        Spot _place = place;
        int _delay = delay, _age;

        public override bool Step(SpellShow show)
        {
            if (_delay < Stays)
                show.Draw(_place, 8, 8, FirstTile + ++_age % Tiles);
            if (_delay > 0)
            {
                _delay--;
                return true;
            }
            _place -= new Spot(0, 2);
            return _place.Y >= Top;
        }
    }

    /// <summary>0x06049118.</summary>
    sealed class SideLight(Spot place, int speed, int delay) : Particle
    {
        const int Film = 5, LastFrame = 8, Right = 320;
        Spot _place = place;
        int _delay = delay, _age;

        public override bool Step(SpellShow show)
        {
            if (_delay > 0)
            {
                if (--_delay == 0)
                    show.SoundOnce(13);
                return true;
            }
            show.DrawFilm(_place + new Spot(20, 16), Film, Math.Min(_age++ / 4, LastFrame), null);
            _place += new Spot(speed, 0);
            return _place.X + 20 is >= 0 and < Right;
        }
    }

    /// <summary>0x06049720 the other way round.</summary>
    sealed class SignOut(Spot place, int angle, int sound) : Particle
    {
        int _radius;

        public override bool Step(SpellShow show)
        {
            if (_radius == 0)
                show.SoundOnce(sound);
            show.Draw(place + show.Way(angle, _radius), 32, 32, 0);
            _radius += 4;
            return _radius < 200;
        }
    }

    /// <summary>Turned over after a second.</summary>
    sealed class Hourglass(Spot place) : Particle
    {
        const int Turned = 60;
        int _left = 120;

        public override bool Step(SpellShow show)
        {
            show._pieces.Add(new(place.X, place.Y, 32, 64, 0, false, _left <= Turned, 0, null));
            return --_left > 0;
        }
    }
}
