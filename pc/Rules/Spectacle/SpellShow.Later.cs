namespace Langrisser.Rules;

/// <summary>The spells that come after scenario 1, and what moves in them.</summary>
public sealed partial class SpellShow
{
    const int BlizzardArea = 4;

    // ------------------------------------------------------------ blast

    int _blastTime;

    /// <summary>0x06044BD4: a light with a tail winds its way to the target, then it bursts twice.</summary>
    IEnumerable<Wait> Blast()
    {
        Begin();
        Spot off = new(8, 4), from = MiddleOf(From) - off;
        Moving before = Add(new BlastLight(from, MiddleOf(_at) - off));
        foreach (int tile in new[] { 32, 36, 40, 44, 48 })
            before = Add(new Follower(before, from, tile));
        _blastTime = 0xFF;
        Add(new BlastClock());
        yield return AllGone;
        Sound(26);
        foreach (var w in FlashWhite())
            yield return w;
        Begin();
        Explode(1);
        yield return Frames(7);
        Explode(1, new(12, 12));
        yield return Frames(7);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>
    /// 0x06044D24 of Langrisser I's program: the light of the blast goes to the target, but its picture has the size nothing
    /// there (0x06048446), so that all wait and see nothing; then it bursts twice.
    /// </summary>
    IEnumerable<Wait> TurnToStone()
    {
        Begin();
        Spot off = new(16, 8);
        _blastTime = 0xFF;                  // nothing counts it down here
        Add(new BlastLight(MiddleOf(From) - off, MiddleOf(_at) - off, seen: false));
        yield return AllGone;
        Begin();
        Explode(1);
        yield return Frames(7);
        Explode(1, new(12, 12));
        yield return Frames(7);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x060484D8: is drawn to the target more and more strongly and shoots past it until it is near enough.</summary>
    sealed class BlastLight(Spot place, Spot goal, bool seen = true) : Moving
    {
        Spot _place = place;
        int _x, _y, _speed = 4, _pull = 1, _count, _age;

        int Part(SpellShow show, int degrees)
        {
            int part = _speed * show.Sine(Math.Min(Math.Abs(degrees), 90)) >> 7;
            return degrees < 0 ? -part : part;
        }

        public override bool Step(SpellShow show)
        {
            Trail = null;
            if (show._blastTime == 0)
                return false;
            _age++;
            _place += new Spot(Part(show, _x), Part(show, _y));
            if (seen)
                show.Draw(_place, 16, 16, (_age & 3) << 2);
            _x += Math.Sign(goal.X - _place.X) * _pull;
            _y += Math.Sign(goal.Y - _place.Y) * _pull;
            if (++_count > 15)
            {
                _count = 0;
                if (_pull == 16)
                    _speed = 2;
                else
                    _pull++;
            }
            if (_age >= 32 && Math.Abs(_place.X - goal.X) <= 8 && Math.Abs(_place.Y - goal.Y) <= 8)
                return false;
            Trail = _place;
            return true;
        }
    }

    /// <summary>0x060485E8.</summary>
    sealed class BlastClock : Particle
    {
        const int Pause = 35;
        int _left = Pause;

        public override bool Step(SpellShow show)
        {
            if (show._blastTime > 0)
                show._blastTime--;
            if (--_left == 0)
            {
                show.Sound(42);
                _left = Pause;
            }
            return show._started - show._done != 1;
        }
    }

    // ------------------------------------------------------------ meteor

    int _redness;

    /// <summary>0x060450DC: seven stones fall about the target; with each the ground grows redder.</summary>
    IEnumerable<Wait> Meteor()
    {
        AreaShown = true;
        Begin();
        for (int i = 0; i < 7; i++)
        {
            int x = _at.X + _rng.Next(5) - 2, y = _at.Y + _rng.Next(3) - 2;
            Add(new Stone(new Cell(x, y), _rng.Next(40) + 70, 15 * i));
        }
        _redness = 0;
        Sound(35);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06048A9C.</summary>
    sealed class Stone(Cell at, int angle, int delay) : Particle
    {
        const int Film = 2, Speed = 8, Frames = 4, Time = 3, Reddest = 16;
        int _delay = delay, _height = 240, _frame, _count;

        public override bool Step(SpellShow show)
        {
            if (_delay > 0)
            {
                if (--_delay == 0)
                {
                    show._tint = (4 * show._redness, -2 * show._redness, -2 * show._redness);
                    show._redness = Math.Min(show._redness + 1, Reddest);
                }
                return true;
            }
            var middle = MiddleOf(at) - show._shake;
            show.DrawFilm(middle + show.Way(angle, _height), Film, _frame, at);
            if (_frame == 0)
            {
                show.Hint(HintKind.StoneFalls, middle + show.Way(angle, _height), at);
                _height -= Speed;
                if (_height > 0)
                    return true;
                _frame = 1;
                show.Hint(HintKind.StoneHits, middle, at);
                show.Add(new Jolt());
                foreach (var off in new Spot[] { new(-24, -24), new(-24, 8), new(8, 8), new(8, -24) })
                    show.Add(new FourDusts(middle + off, at));
                show.Sound(35);
                return true;
            }
            if (++_count < Time)
                return true;
            _count = 0;
            return ++_frame < Frames;
        }
    }

    /// <summary>0x06048A50: the screen jumps, less and less.</summary>
    sealed class Jolt : Particle
    {
        int _width = 8;
        bool _down;

        public override bool Step(SpellShow show)
        {
            _down = !_down;
            show._shake += new Spot(0, _down ? _width : -_width);
            return _down || --_width > 0;
        }
    }

    /// <summary>
    /// 0x06048978. The original gives up its slot first and goes on reading its place there, so the one that takes the slot
    /// moves those that come after it.
    /// </summary>
    sealed class FourDusts(Spot place, Cell at) : Particle
    {
        public override bool Step(SpellShow show)
        {
            int slot = Array.IndexOf(show._particles, this);
            show.Release(this);
            var from = place;
            bool turned = false;
            foreach (var (off, flips) in new[] { (new Spot(0, 0), false), (new Spot(0, 16), false), (new Spot(16, 16), true), (new Spot(16, 0), true) })
            {
                var dust = show.Add(new Dust(from + off, turned ^ flips, at));
                if (show._particles[slot] == dust)
                    (from, turned) = (from + off, turned ^ flips);
            }
            return true;
        }
    }

    /// <summary>0x06048920.</summary>
    sealed class Dust(Spot place, bool flipped, Cell at) : Particle
    {
        const int Tile = 120, Time = 2, Frames = 5;
        int _age;

        public override bool Step(SpellShow show)
        {
            show.Draw(place, 8, 8, Tile + _age / Time, at, flipped);
            return ++_age < Time * Frames;
        }
    }

    // ------------------------------------------------------------ blizzard

    /// <summary>0x0604520C: ice falls on every enemy of the area and ten more about the first of them.</summary>
    IEnumerable<Wait> Blizzard()
    {
        Begin();
        var hit = InArea(BlizzardArea, friends: false).Select(CellOf).ToList();
        foreach (var c in hit.Take(Slots))
            Add(new Icicle(MiddleOf(c) - new Spot(8, 80), 8 * _started, true, c));
        if (hit.Count == 0)
            Sound(21);
        else
        {
            for (int i = 0; i < 10 && _started < Slots; i++)
            {
                int delay = _rng.Next(20), y = (_rng.Next(4) + 6) * 8 - 120, x = (_rng.Next(10) + 6) * 8 - 72;
                Add(new Icicle(MiddleOf(hit[0]) + new Spot(x, y), delay, false, hit[0]));
            }
            Sound(13);
            _tint = Blue;
        }
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06048C48.</summary>
    sealed class Icicle(Spot place, int delay, bool breaks, Cell at) : Particle
    {
        const int Film = 3, Whole = 24, Frames = 8;
        /// <summary>How it grows, from the last to the first. The original's table is one too short; the 9 is what its code finds there.</summary>
        static readonly int[] Growing = [16, 8, 0, 9];
        Spot _place = place;
        int _delay = delay, _fall = 64, _frame, _time, _stays = 20;

        public override bool Step(SpellShow show)
        {
            if (_delay > 0)
            {
                if (--_delay < 8)
                    show.Draw(_place, 16, 32, Growing[_delay / 2], at);
                return true;
            }
            if (_frame == 0)
            {
                show.Draw(_place, 16, 32, Whole, at);
                _place += new Spot(0, 4);
                _fall -= 4;
                if (_fall == 0)
                {
                    _frame = 1;
                    show.SoundOnce(52);
                    show.Hint(HintKind.IceBreaks, _place + new Spot(8, 24), at);
                }
                return true;
            }
            if (!breaks)
                return false;
            show.DrawFilm(_place + new Spot(-4, 2), Film, _frame - 1, at);
            if (_time > 0)
            {
                _time--;
                return true;
            }
            _time = 4;
            if (_frame < Frames)
            {
                _frame++;
                return true;
            }
            _time = 0;
            return --_stays > 0;
        }
    }

    // ------------------------------------------------------------ tornado

    Spot _sway;
    bool _whirlOver;

    /// <summary>0x06045408.</summary>
    IEnumerable<Wait> Tornado()
    {
        var foot = MiddleOf(_at) + new Spot(0, 24);
        Begin();
        Add(new Sway());
        foreach (var (x, y, pause) in new[] { (20, 0, 20), (-52, -12, 30), (-20, 0, 12), (36, -4, 34) })
            Add(new Whirled(foot + new Spot(x, y), pause, _at));
        foreach (int delay in new[] { 80, 128, 256, 200 })
            Add(new Debris(foot, delay, _at));
        AddWhirl(foot - new Spot(40, 16), 0, _at);
        Sound(36);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06047324: four strips side by side.</summary>
    void AddWhirl(Spot place, int speed, Cell? at)
    {
        for (int i = 0; i < 4; i++)
            Add(new Whirl(place + new Spot(16 * i, 0), 16 * i, speed, at));
    }

    /// <summary>0x06049030: moves the whole whirl and ends it after three rounds.</summary>
    sealed class Sway : Particle
    {
        const int Way = 0x06075880, Places = 24, Time = 5;
        int _place, _left = 1, _rounds = 3;

        public override bool Step(SpellShow show)
        {
            if (--_left > 0)
                return true;
            _left = Time;
            show._sway = new(show._t.S16(show._t.At(Way) + 4 * _place), show._t.S16(show._t.At(Way) + 4 * _place + 2));
            if (++_place == Places)
            {
                _place = 0;
                _rounds--;
            }
            if (_place % 12 == 0)
                show.Sound(36);
            show._whirlOver |= _rounds == 0;
            return _rounds > 0;
        }
    }

    /// <summary>0x06048D98.</summary>
    sealed class Whirl(Spot place, int tile, int speed, Cell? at) : Particle
    {
        const int Other = 64, Width = 320;
        Spot _place = place;
        int _age;

        public override bool Step(SpellShow show)
        {
            var p = _place + show._sway;
            int shown = tile + (_age++ & 1) * Other;
            show.Draw(p - new Spot(0, 48), 16, 64, shown, at);
            if (tile == 32)
                show.Hint(HintKind.WhirlTurns, p + new Spot(0, 12), at);
            show.Draw(p - new Spot(0, 64), 16, 16, shown + 8, at);
            foreach (int y in new[] { 96, 128, 160, 192 })
                show.Draw(p - new Spot(0, y), 16, 32, shown, at);
            _place += new Spot(speed, 0);
            return !show._whirlOver && (speed == 0 || _place.X + Left is >= -64 and < Width);
        }
    }

    /// <summary>0x06048F00: dust at the foot.</summary>
    sealed class Whirled(Spot place, int pause, Cell at) : Particle
    {
        const int Tile = 129, Frames = 6;
        readonly int _pause = pause;
        int _delay = -1, _frame;

        public override bool Step(SpellShow show)
        {
            if (_delay < 0)
                _delay = _pause;
            if (_delay > 0)
                _delay--;
            else
            {
                show.Draw(place + show._sway, 8, 8, Tile + _frame, at);
                if (++_frame == Frames)
                    (_frame, _delay) = (0, _pause);
            }
            return !show._whirlOver;
        }
    }

    /// <summary>0x06048F78: something that circles and climbs.</summary>
    sealed class Debris(Spot foot, int delay, Cell at) : Particle
    {
        const int Way = 0x06075808, Places = 30, Film = 4, Highest = 160;
        int _delay = delay, _place, _height;
        bool _over;

        public override bool Step(SpellShow show)
        {
            if (_over)
                return false;
            if (_delay > 0)
            {
                _delay--;
                return true;
            }
            var way = new Spot(show._t.S16(show._t.At(Way) + 4 * _place), show._t.S16(show._t.At(Way) + 4 * _place + 2) - _height);
            show.DrawFilm(foot + way + show._sway, Film, (show._pictures & 1) + (_place >= Places / 2 ? 2 : 0), at);
            if (++_place == Places)
            {
                _place = 0;
                _height = _height + 8 > Highest ? 0 : _height + 8;
            }
            _over = show._whirlOver;
            return true;
        }
    }

    // ------------------------------------------------------------ earthquake

    /// <summary>0x0604577C.</summary>
    IEnumerable<Wait> Earthquake()
    {
        const int across = 0x0607567C, down = 0x06075688;
        Sound(23);
        Begin();
        Add(new Quake());
        for (int i = 0; i < 12; i++)
            Add(new Bolt(MiddleOf(new Cell(From.X + _t.S8(_t.At(across) + i), From.Y + _t.S8(_t.At(down) + i))), 10 * i, null));
        Sound(38);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06049190: the screen swings to and fro, wider and wider and then less again.</summary>
    sealed class Quake : Particle
    {
        const int Widest = 9;
        int _left = 121, _edge = 8, _now = 4;
        bool _calms;

        public override bool Step(SpellShow show)
        {
            if (--_left == 0)
            {
                show._shake = default;
                return false;
            }
            show._shake = new(_now, 0);
            show.Hint(HintKind.GroundShakes, show._onStage ? show._stage : MiddleOf(show.From), null);
            if (_edge == _now)
            {
                bool right = _edge >= 0;
                (_edge, _now) = (~_edge, right ? -1 : 1);
                if (right)
                    return true;
                if (_edge > Widest)
                    (_edge, _calms) = (_edge - 1, true);
                else
                    _edge += _calms ? -1 : 2;
                return true;
            }
            int step = _now < 0 ? -1 : 1;
            _now += step;
            if (!_calms && _now != _edge)
                _now += step;
            return true;
        }
    }

    // ------------------------------------------------------------ sleep, mute, zone, decline

    /// <summary>0x0604621C.</summary>
    IEnumerable<Wait> Sleep()
    {
        Sound(49);
        Begin();
        Add(new Mist(MiddleOf(_at) - new Spot(56, 56), _at));
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x060494C8: one large picture that grows and shrinks while its colours run round.</summary>
    sealed class Mist(Spot place, Cell at) : Particle
    {
        const int Tile = 16, Size = 112, Round = 44, Colours = 14, Lasts = 144;
        int _age;

        public override bool Step(SpellShow show)
        {
            int now = ++_age % Round;
            show._turn = now / 3 % Colours;
            show._pieces.Add(new(place.X, place.Y, Size, Size, Tile, false, false, 4 * ((now > Round / 2 - 1 ? Round - now : now) - 11), at));
            return _age < Lasts;
        }
    }

    /// <summary>0x06045EB4: six rings fly to places around the target, then they close in.</summary>
    IEnumerable<Wait> Mute()
    {
        Begin();
        var from = MiddleOf(From);
        for (int i = 0; i < 6; i++)
        {
            var goal = MiddleOf(_at) + Way(i * 60, 80);
            Add(new FlyingRing(from, Direction(from, goal), Distance(from, goal)));
        }
        Sound(32);
        yield return AllGone;
        Begin();
        for (int i = 0; i < 18; i++)
            Add(new ClosingRing(i * 60 % 360, 2 * i));
        yield return AllGone;
        Sound(51);
        foreach (var m in TargetMembers)
            Hint(HintKind.TakesHold, MiddleOf(CellOf(m)), CellOf(m));
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06049630.</summary>
    sealed class FlyingRing(Spot from, int angle, int way) : Particle
    {
        const int Steps = 16;
        int _step;

        public override bool Step(SpellShow show)
        {
            show.Draw(from + show.Way(angle, way * _step / Steps) - new Spot(4, 4), 32, 32, 0);
            return way * ++_step / Steps < way;
        }
    }

    /// <summary>0x060496A8.</summary>
    sealed class ClosingRing(int angle, int delay) : Particle
    {
        int _delay = delay, _radius = 80;

        public override bool Step(SpellShow show)
        {
            show.Draw(MiddleOf(show._at) + show.Way(angle, _radius) - new Spot(16, 16), 32, 32, 0, show._at);
            if (_delay > 0)
            {
                _delay--;
                return true;
            }
            return (_radius -= 3) > 0;
        }
    }

    enum ZoneState { Waits, Called, Closes }
    ZoneState _zone;

    /// <summary>0x060462B4.</summary>
    IEnumerable<Wait> Zone()
    {
        Begin();
        foreach (int angle in new[] { 0, 180, 90, 270 })
            Add(new ZoneLights(angle));
        _zone = ZoneState.Waits;
        yield return Frames(0x16);
        _zone = ZoneState.Called;
        for (int i = 0; i < 5; i++)
        {
            Sound(32);
            yield return Frames(0x16);
        }
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06049830: four lights in a row circle around the target and draw nearer.</summary>
    sealed class ZoneLights(int angle) : Particle
    {
        const int Film = 8, Widest = 98;
        int _age, _spin;

        public override bool Step(SpellShow show)
        {
            if (_age == Widest)
                return false;
            int radius = Widest - _age, turned = 10 * _age;
            if (show._zone != ZoneState.Closes)
            {
                if (show._zone == ZoneState.Called && _spin == 0)
                    show._zone = ZoneState.Closes;
                turned = _spin = Turn(_spin + 30);
                radius = Widest;
            }
            for (int i = 0; i < 4; i++)
                show.DrawFilm(MiddleOf(show._at) + show.Way(Turn(turned + angle + 40 - 10 * i), radius), Film, _age % 6, show._at);
            if (show._zone != ZoneState.Waits)
                _age++;
            return true;
        }
    }

    /// <summary>0x060468D0.</summary>
    IEnumerable<Wait> Decline()
    {
        const int time = 136;
        Begin();
        var p = MiddleOf(_at) - new Spot(16, 6);
        foreach (int start in new[] { 0, 9 })
            Add(new Orbit(p, start, time, true, _at));
        Add(new Image(p, 0, time, time, ImageMode.Solid, _at));
        Sound(50);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06049CD8 and 0x06049E28: a pillar of light that runs around on an ellipse.</summary>
    sealed class Orbit(Spot place, int start, int time, bool large, Cell? at) : Particle
    {
        const int Way = 0x060758F0, Places = 18, Hidden = 13;
        int _place = start, _left = time;

        public override bool Step(SpellShow show)
        {
            if (_place != Hidden)
            {
                int U8(int i) => show._t.U8(show._t.At(Way) + 3 * _place + i);
                for (int i = 0; i < 4; i++)
                    if (large)
                        show.Draw(place + new Spot(2 * U8(0) - 18, 2 * U8(1) - 28 - 16 * i), 8, 16, 32 + 2 * U8(2), at);
                    else
                        show.Draw(place + new Spot(U8(0) - 12, U8(1) - 18 - 16 * i), 8, 8, 48 + U8(2), at);
            }
            _place = (_place + 1) % Places;
            return --_left > 0;
        }
    }

    enum ImageMode { Blinking, Solid, Flowing }

    /// <summary>0x06049C40.</summary>
    sealed class Image(Spot place, int speed, int age, int left, ImageMode mode, Cell? at) : Particle
    {
        const int Film = 9, Width = 320;
        Spot _place = place;
        int _age = age, _left = left;
        ImageMode _mode = mode;

        public override bool Step(SpellShow show)
        {
            _age++;
            if (_mode == ImageMode.Blinking && (_age & 4) == 0 || _mode == ImageMode.Flowing && (_age & 1) == 0)
                return true;
            show.DrawFilm(_place + new Spot(16, 16), Film, 0, at);
            if (_mode == ImageMode.Flowing)
            {
                if (_left > 0)
                {
                    _left--;
                    return true;
                }
                _place += new Spot(speed, 0);
                return _place.X + Left is >= -64 and < Width;
            }
            if (--_left > 0)
                return true;
            if (!show._onStage || _mode == ImageMode.Blinking)
                return false;
            (_mode, _left) = (ImageMode.Blinking, 30);
            return true;
        }
    }

    // ------------------------------------------------------------ teleport and summoning

    /// <summary>0x060463AC.</summary>
    IEnumerable<Wait> TeleportAway()
    {
        Sound(46);
        Begin();
        foreach (var m in TargetMembers)
            Add(new Beam(MiddleOf(CellOf(m)) - new Spot(4, 0), 5, m, false));
        yield return AllGone;
        Gone.UnionWith(TargetMembers);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x060464E8.</summary>
    IEnumerable<Wait> TeleportHere()
    {
        Sound(46);
        Begin();
        foreach (var m in TargetMembers)
        {
            Gone.Add(m);
            Add(new Beam(MiddleOf(CellOf(m)) - new Spot(4, 0), 7, m, true));
        }
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06049988: whoever comes flickers while the light is at its brightest.</summary>
    sealed class Beam(Spot place, int frames, Member member, bool comes) : Particle
    {
        const int Film = 8, Time = 6, Brightest = 3, LongTime = 18;
        int _frame, _left = Time;

        public override bool Step(SpellShow show)
        {
            if (_frame == 0 && _left == Time)
                show.Hint(HintKind.Travels, MiddleOf(CellOf(member)), CellOf(member));
            show.DrawFilm(place, Film, _frame, CellOf(member));
            if (--_left == 0)
            {
                _left = ++_frame == Brightest ? LongTime : Time;
                if (_frame < frames)
                    return true;
                if (comes)
                    show.Gone.Remove(member);
                return false;
            }
            if (_frame == Brightest && comes)
            {
                if (_left % 2 == 0)
                    show.Gone.Add(member);
                else
                    show.Gone.Remove(member);
            }
            return true;
        }
    }

    /// <summary>0x06046AD0 and 0x060469C0.</summary>
    IEnumerable<Wait> RiseMonster()
    {
        const int time = 204;
        Begin();
        var p = MiddleOf(_at) - new Spot(8, 6);
        foreach (int start in new[] { 0, 9 })
            Add(new Orbit(p, start, time, false, _at));
        Add(new Rising());
        Add(new Circle(p, time, _at));
        Sound(43);
        foreach (var w in Finish())
            yield return w;
    }

    /// <summary>0x06049EC8: a row of dots every four pictures.</summary>
    sealed class Rising : Particle
    {
        int _left = 40;

        public override bool Step(SpellShow show)
        {
            if (--_left > 0)
                return true;
            _left = 4;
            return ++show.Risen < CellSize;
        }
    }

    /// <summary>0x06049D80: a quarter of the magic circle, drawn four times.</summary>
    sealed class Circle(Spot place, int time, Cell at) : Particle
    {
        const int Tile = 16, Time = 10;
        int _shape = 1, _change = 1, _left = Time, _time = time;

        public override bool Step(SpellShow show)
        {
            show.Hint(HintKind.CircleTurns, place + new Spot(8, 8), at);
            int tile = Tile + 4 * (_shape & 3);
            foreach (var (x, y) in new[] { (-8, -8), (8, -8), (8, 8), (-8, 8) })
                show.Draw(place + new Spot(x, y), 16, 16, tile, at, x > 0, y > 0);
            if (--_left == 0)
            {
                _left = Time;
                _shape -= _change;
                _change = _shape switch { 1 => 1, 3 => -1, _ => _change };
            }
            return --_time > 0;
        }
    }
}
