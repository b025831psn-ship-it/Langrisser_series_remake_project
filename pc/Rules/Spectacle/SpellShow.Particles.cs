#pragma warning disable CS9124    // the start values are kept on purpose: the sparks begin again
namespace Langrisser.Rules;

/// <summary>What moves. Every class is one function of the original between 0x06048224 and 0x0604A0E0.</summary>
public sealed partial class SpellShow
{
    const int Spark = 34;                   // the smallest dot of light in the picture of the healing spells

    abstract class Particle
    {
        /// <summary>One picture; false when it is over.</summary>
        public abstract bool Step(SpellShow show);
    }

    /// <summary>Has a place that others can follow; none once it is gone.</summary>
    abstract class Moving : Particle
    {
        public Spot? Trail { get; protected set; }
    }

    /// <summary>
    /// 0x06048224: a light runs five times between the eight points around the caster, comes back to where it began and flies to the target.
    /// Its three shadows are where the one before them was a picture ago.
    /// </summary>
    sealed class ArrowLight(SpellShow show, int[] points, int number, int shadow, ArrowLight? before) : Moving
    {
        const int Speed = 6, Middle = 8;
        readonly Spot _caster = MiddleOf(show.From), _target = MiddleOf(show._at);
        int _delay = shadow, _next = 4 * number, _from = Middle, _to = number, _legs = 5, _gone = 1;
        Spot? _now;
        int _length = show.Distance(MiddleOf(show.From), MiddleOf(show.From) + Point(show, number));
        bool _begun;

        static Spot Point(SpellShow show, int n) => new(show._t.S16(show._t.At(ArrowPoints) + 4 * n), show._t.S16(show._t.At(ArrowPoints) + 4 * n + 2));

        public override bool Step(SpellShow show)
        {
            if (_delay > 0)
            {
                _delay--;
                return true;
            }
            if (before == null)
                return Lead(show);
            if (!before._begun)
                return true;
            _begun = true;
            if (before.Trail is not { } place)
            {
                Trail = null;
                return false;
            }
            if (_now != place)
                (Trail, _now) = (_now ?? place, place);
            show.Draw(place - new Spot(8, 8), 16, 16, 4 * shadow);
            return true;
        }

        bool Lead(SpellShow show)
        {
            var start = _caster + Point(show, _from);
            var goal = _legs == 0 ? _target : _caster + Point(show, _to);
            var place = start + show.Way(show.Direction(start, goal), _gone);
            (Trail, _now, _begun) = (_now ?? place, place, true);
            show.Draw(place - new Spot(8, 8), 16, 16, 0);
            if (_gone < _length)
            {
                _gone += Speed;
                return true;
            }
            if (_legs == 0)
            {
                Trail = null;
                return false;
            }
            _gone = 1;
            _from = _to;
            start = _caster + Point(show, _from);
            if (--_legs == 0)
            {
                _length = show.Distance(start, _target);
                return true;
            }
            _to = points[_next++];
            _length = show.Distance(start, _caster + Point(show, _to));
            show.SoundOnce(29);
            return true;
        }
    }

    /// <summary>0x0604882C and 0x060487A8: circles around the caster, wider and slower, then runs straight to the target.</summary>
    sealed class FireBall(Spot middle, int angle, int radius, Spot place) : Moving
    {
        const int Speed = 6, Widest = 96;
        Spot _middle = middle, _place = place;
        int _angle = angle, _radius = radius, _turn = 8, _time = 136, _count;

        public Spot Place => _place;

        public override bool Step(SpellShow show)
        {
            if (_time == 0)
                return Home(show);
            _time--;
            show.Draw(_place with { Y = _place.Y + (_time & 1) }, 16, 16, 0);
            _angle = Turn(_angle - _turn);
            _place = _middle + show.Way(_angle, _radius);
            if (_radius < Widest)
                _radius++;
            if (++_count > 15)
                (_count, _turn) = (0, Math.Max(0, _turn - 1));
            if (_time == 0)
                _middle = MiddleOf(show._at) - new Spot(8, 8);
            Trail = _place;
            return true;
        }

        bool Home(SpellShow show)
        {
            show.Draw(_place, 16, 16, 0);
            var way = _middle - _place;
            _place += new Spot(Math.Clamp(way.X, -Speed, Speed), Math.Clamp(way.Y, -Speed, Speed));
            Trail = way == default ? null : _place;
            return way != default;
        }
    }

    /// <summary>0x06048644: is every other picture where the one before it was.</summary>
    sealed class Follower(Moving before, Spot place, int tile) : Moving
    {
        Spot? _next = place, _shown = place;
        int _timer = 2;

        public override bool Step(SpellShow show)
        {
            if (--_timer == 0)
            {
                _timer = 2;
                (_shown, _next) = (_next, before.Trail);
            }
            Trail = _shown;
            if (_shown is { } p)
                show.Draw(p, 16, 16, tile);
            return _shown != null;
        }
    }

    /// <summary>0x060486B4: a bolt from the sky that flickers between two pictures, then two pictures of the strike.</summary>
    sealed class Bolt(Spot middle, int delay, Cell? at) : Particle
    {
        const int Film = 1, Time = 3, Fall = 80;
        int _delay = delay, _step, _left = Time;

        public override bool Step(SpellShow show)
        {
            if (_delay > 0)
            {
                _delay--;
                return true;
            }
            int frame = show._t.S8(show._t.At(ChangeOfBolt) + _step);
            if (frame < 0)
                return false;
            show.DrawFilm(middle - new Spot(0, Fall), Film, frame, at);
            show.Hint(_step == 0 && _left == Time ? HintKind.BoltStrikes : HintKind.BoltStands, middle, at);
            if (--_left == 0)
                (_left, _step) = (Time, _step + 1);
            return true;
        }
    }

    /// <summary>0x0604A0E0: flies outwards and grows, then burns out.</summary>
    sealed class Puff(Spot middle, int angle, int way, int delay, Cell at) : Particle
    {
        const int Film = 13, Frames = 6, Time = 6;
        int _delay = delay, _gone = 1, _frame, _left = Time;

        public override bool Step(SpellShow show)
        {
            if (_delay > 0)
            {
                _delay--;
                return true;
            }
            if (_gone == 1)
                show.Hint(HintKind.Bursts, middle + show.Way(angle, way / 2), at);
            show.DrawFilm(middle + new Spot(2, 0) + show.Way(angle, _gone), Film, _frame, at, Explosion, _gone);
            if (_gone + 1 != way)
            {
                _gone++;
                return true;
            }
            if (--_left > 0)
                return true;
            _left = Time;
            return ++_frame < Frames;
        }
    }

    /// <summary>0x060490CC, 0x0604937C, 0x06049BF8: pictures one after the other on the same place.</summary>
    sealed class Film(Spot place, int film, int frames, int first, int time, Cell at) : Particle
    {
        int _frame, _left = first;

        public override bool Step(SpellShow show)
        {
            show.DrawFilm(place, film, _frame, at);
            if (--_left > 0)
                return true;
            _left = time;
            return ++_frame < frames;
        }
    }

    /// <summary>0x060497E4.</summary>
    sealed class Glow(Spot place, Cell at) : Particle
    {
        int _time;

        public override bool Step(SpellShow show)
        {
            show.Draw(place, 16, 16, 16 + 4 * (_time / 6), at);
            return ++_time < 5 * 6;
        }
    }

    /// <summary>0x060492D8: outwards, slower and slower.</summary>
    sealed class BurstSpark(Spot middle, int angle, int speed, Cell at) : Particle
    {
        int _speed = speed, _radius, _life = 32, _slower = 4, _sound = 1;

        public override bool Step(SpellShow show)
        {
            show.Draw(middle + show.Way(angle, _radius), 8, 8, Spark, at);
            if (--_sound == 0)
            {
                _sound = 20;
                show.SoundOnce(7);
            }
            _radius += _speed;
            if (--_life == 0)
                return false;
            if (--_slower == 0)
                (_slower, _speed) = (6, Math.Max(1, _speed - 1));
            return true;
        }
    }

    /// <summary>0x06049240: the faster ones come as many times more.</summary>
    sealed class SpiralIn(Spot middle, int angle, int speed, Cell at) : Particle
    {
        const int Far = 128;
        int _angle = angle, _radius = Far, _rounds = speed;

        public override bool Step(SpellShow show)
        {
            show.Draw(middle + show.Way(_angle, _radius), 8, 8, Spark, at);
            _radius -= speed;
            if (_radius >= 0)
            {
                _angle = Turn(_angle - 8);
                return true;
            }
            (_angle, _radius) = (angle, Far);
            return --_rounds > 0;
        }
    }

    /// <summary>0x06049AC4. On the stage they run straight.</summary>
    sealed class SpiralOut(Spot middle, int angle, int speed, int tile, int? sound, Cell? at = null, bool turns = false, bool changes = false) : Particle
    {
        const int Near = 12, Far = 128, Flips = 0x060758E0, Changes = 0x060758E8;
        int _angle = angle, _radius = Near, _rounds = speed, _sound = 1, _pause = 30;

        public override bool Step(SpellShow show)
        {
            var p = middle + show.Way(_angle, _radius);
            int flips = turns ? show._t.U16(show._t.At(Flips) + (_sound + (_sound < 0 ? 1 : 0) & 6)) >> 14 : 0;
            int shown = changes ? show._t.U8(show._t.At(Changes) + _sound % 6) : tile;      // below 0 the original reads what lies before its table
            show._pieces.Add(new(p.X, p.Y, 16, 16, shown, (flips & 1) != 0, (flips & 2) != 0, 0, at));
            if (--_sound == 0 && _pause != 0)
            {
                (_sound, _pause) = (_pause, _pause - 10);
                if (sound is { } n)
                    show.SoundOnce(n);
            }
            _radius += speed;
            if (_radius < Far)
            {
                if (!show._onStage)
                    _angle = Turn(_angle - 8);
                return true;
            }
            (_angle, _radius) = (angle, Near);
            return --_rounds > 0;
        }
    }

    /// <summary>0x060493C4: four sparks that turn around a flying middle.</summary>
    sealed class TurningLight(Spot from, int angle, int way) : Particle
    {
        const int Flight = 64, Stay = 32, Radius = 20;
        int _time, _turn;

        public override bool Step(SpellShow show)
        {
            var middle = from + show.Way(angle, way * Math.Min(_time, Flight) / Flight);
            for (int i = 0; i < 4; i++)
                show.Draw(middle + show.Way(Turn(_turn - 90 * i), Radius), 8, 8, Spark);
            _turn = Turn(_turn - 14);
            return ++_time < Flight + Stay;
        }
    }

    /// <summary>0x06049720: a sign that circles inwards.</summary>
    sealed class RingSign(Spot middle, int angle, int sound, Cell at) : Particle
    {
        int _angle = angle, _radius = 200, _sound = 1, _pause = 30;

        public override bool Step(SpellShow show)
        {
            show.Draw(middle + show.Way(_angle, _radius) - new Spot(8, 8), 32, 32, 0, at);
            if (--_sound == 0 && _pause != 0)
            {
                (_sound, _pause) = (_pause, _pause - 10);
                show.SoundOnce(sound);
            }
            _radius -= 2;
            _angle = Turn(_angle + 9);
            return _radius > 0;
        }
    }
}
