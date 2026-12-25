using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>The parts of the screen that a battle plays on.</summary>
public sealed record Theatre(MapScene Scene, Texts Texts, Overlay Overlay, Hud Hud, TalkWindow Talk, FightScreen Fights, Windows Windows,
    ColorRect Curtain, Func<IMapView> View, Entrance Entrance, params IMapView[] Views)
{
    /// <summary>A fight on its own screen, with what leads to it.</summary>
    public async Task Fight(FightScene f, bool story = false)
    {
        bool dives = Settings.Now.Dives && !Pace.Skipping && await Entrance.Play(f.Attacker, f.Defender);
        await Fights.Play(f, Scene.Battle, story, entrance: dives ? Entrance : null);
    }

    public void EachView(Action<IMapView> tell) => Array.ForEach(Views, tell);
}

/// <summary>Plays what the rules report, one record after the other, and brings back the answers to their questions.</summary>
public partial class Director(Theatre stage) : Node
{
    public Director() : this(null!) { }

    /// <summary>
    /// 0x0601A3A4, measured in the running original: a cell takes 4 pictures of 6 dots, only in the story 16 pictures of
    /// 1.5 dots. The feet change every twelve dots, in the story every six. 0x06070F6C: faster at the fast game speed, and on the map while the button that takes back is held.
    /// </summary>
    static double CellTime => (Settings.Now.FastWalk, Pace.Hurries) switch { (true, false) => 4, (true, true) => 2, (false, false) => 6, _ => 3 } / 60.0;
    static double StoryCellTime => (Settings.Now.FastWalk ? 16 : 24) / 60.0;
    const int Strides = 2, StoryStrides = 4;
    const float DotsPerCell = 24;
    /// <summary>After a walk, and more between soldiers who follow their commander one after the other.</summary>
    /// <summary>0x06028420, 0x0602857C: texts and time of the notices at the slow game speed.</summary>
    const int Waiting = 132, Resting = 133;
    const double NoticeTime = 21 * Pace.Picture;
    const double WalkRest = 3 * Pace.Picture, FollowerRest = 6 * Pace.Picture;
    /// <summary>In events, between the cursor's way to the goal and the walk (0x060271AC).</summary>
    const int BeforeWalk = 11;
    /// <summary>0x06028D50: the computer's cursor rests a little longer at whoever acts and where he will act.</summary>
    static int ComputersLook(Member m) => m.Unit.Side == 1 ? 0 : m.IsCommander ? 8 : 5;
    /// <summary>0x0602070C, 0x06020760: the command range goes before a story begins and comes back after it.</summary>
    const int HideRange = 5, ShowRange = 4;
    const double BannerTime = 121 * Pace.Picture;
    /// <summary>How far from the middle of the view somebody may be before the view follows; closer for whoever talks.</summary>
    static readonly Vector2 Comfort = new(5, 3), TalkComfort = new(2, 1);
    /// <summary>0x06017514, 0x0601D90C: outside the player's own orders the cursor takes 3 pictures for a cell and then rests.</summary>
    const double CursorTime = 3 * Pace.Picture, CursorRest = 9 * Pace.Picture;

    readonly SpellPictures _spells = new(stage);

    /// <summary>Whether fights are shown on their own screen.</summary>
    public bool FightScenes { get; set; } = true;
    /// <summary>Records without a picture yet, for checks.</summary>
    public static HashSet<string> Missing { get; } = [];

    /// <summary>For checks: told of every record before (false) and after (true) it is shown.</summary>
    internal static Func<Director, Show, bool, Task>? Watched { get; set; }

    Battle Battle => stage.Scene.Battle;
    MapScene Scene => stage.Scene;
    internal Texts Texts => stage.Texts;

    public async Task Play(IEnumerable<Show> shows)
    {
        foreach (var show in shows)
        {
            HoldBack(show);
            if (IsStory(show) is { } story)
            {
                if (story && !Scene.Story && Scene.ShowsRange && !Dark)
                {
                    Scene.Story = true;
                    await Pace.Pictures(this, HideRange);
                }
                Scene.Story = story;
            }
            if (show is not (Say or AskOfThree))
                stage.Talk.Close();
            if (Watched is { } watched)
                await watched(this, show, false);
            await Play(show);
            if (Watched is { } after)
                await after(this, show, true);
        }
        stage.Talk.Close();
        Sounds.Louder();
        bool wasStory = Scene.Story;
        (Scene.Story, Scene.CursorHidden) = (false, false);
        if (wasStory && !Dark && Scene.ShowsRange)
            await Pace.Pictures(this, ShowRange);
    }

    /// <summary>
    /// The rules are already past what is to be shown now: until the view is there everybody is seen as before, not where he
    /// will come to stand.
    /// </summary>
    void HoldBack(Show show)
    {
        switch (show)
        {
            case Walk { Way.Count: > 0 } w:
                Scene.Poses[w.Member] = new Pose { Cell = new(w.From.X, w.From.Y) };
                break;
            case Appear a:
                foreach (var m in a.Members)
                    Scene.Poses[m] = new Pose { Hidden = true };
                break;
            case Vanish v:
                foreach (var m in v.Unit.All.Where(m => m.X != 255 && m.Exists))
                    Scene.Poses[m] = new Pose { StillThere = true };
                break;
        }
    }

    /// <summary>Whether this belongs to an event or to the battle itself; null for what comes in both.</summary>
    static bool? IsStory(Show show) => show switch
    {
        Say or AskYesNo or AskOfThree or Rules.Walk or EventFight or EventSpell or Camera or MoveCursor or Rules.Appear or Rules.Vanish or HideCursor or Rules.Fade => true,
        PhaseBanner or Marched or FightScene or SpellCast or Recovered or Waited or Rules.LookAt or Summoned or Arrived or PlacesFound => false,
        _ => (bool?)null,
    };

    async Task Play(Show show)
    {
        switch (show)
        {
            // talking
            case Say s: await Talk(s.Speaker, s.Text, Sounds.VoicesOf(Battle.Save.Scenario, s.Text, s.Voices)); break;
            case AskYesNo q:
                await Talk(q.Speaker, q.Text, asks: true);
                q.Answer = await OrderWindows.AskYesNo(stage.Windows, Texts, stage.Talk);
                break;
            case AskOfThree q:
                await LookAt(q.Speaker.At);
                q.Answer = await OrderWindows.AskOfThree(stage.Windows, [.. q.Texts.Select(t => Texts.Line("dialogue", t))]);
                break;

            // figures
            case Appear a: await Enter(a.Unit, a.Members); break;
            case Summoned s: await Call(s.Monster); break;
            case Vanish v: await Vanish([.. v.Unit.All.Where(m => m.Exists)]); break;
            case Fall f: await Explode(f.Members); break;
            case Walk w:
                await GoTo(w.To, Comfort);
                if (!Dark)
                    await Pace.Pictures(this, BeforeWalk);
                if (w.Way.Count > 0)
                    await Walk(w.Member, w.From, w.Way, story: true);
                break;
            case Marched m:
                if (!m.Follows || !Settings.Now.FastWalk && Battle.Units.Any(u => u.Side != 1 && u.All.Contains(m.Member)))                             // 0x06028670: the cursor goes ahead to where he will stand
                {
                    Scene.Poses[m.Member] = new Pose { Cell = new(m.From.X, m.From.Y) };
                    await ComputerGoesTo(m.Way[^1], m.Member);
                }
                await Walk(m.Member, m.From, m.Way);
                if (m.Follows)
                    await Pace.Seconds(this, FollowerRest);
                break;
            case Teleport t: await CarryAway(t); break;
            case Arrived a:
                await GoTo(new Cell(a.Unit[0].X, a.Unit[0].Y), Comfort, rest: 0);
                await _spells.Arrive(a.Caster, a.Unit);
                Sounds.Silence();
                break;
            case RiseAsVampire r: await Message($"{NameOf(r.Unit)}{Particle(r.Unit, "이", "가")}\n뱀파이어로 되살아났다!", r.Unit); break;
            case Recovered { Rested: true, Members: [{ Unit.Side: not 1 } m] } r when !Settings.Now.FastWalk:
                await stage.Hud.Notice(Texts.System(Resting), () => Recover(r));
                break;
            case Recovered r: await Recover(r); break;
            case Waited w:
                if (Settings.Now.FastWalk)
                    break;
                await GoTo(new Cell(w.Unit[0].X, w.Unit[0].Y), Comfort);
                await stage.Hud.Notice(Texts.System(Waiting), () => Pace.Seconds(this, NoticeTime));
                break;
            case LookAt l:
                await ComputerGoesTo(new Cell(l.Unit[0].X, l.Unit[0].Y), l.Unit[0]);
                break;

            // fights and spells
            case FightScene f:
                var goal = new Cell(f.Defender.X, f.Defender.Y);
                if (f.Attacker.Unit.Side == 1)
                    await GoTo(goal, Comfort);
                else
                {
                    await ComputerGoesTo(new Cell(f.Attacker.X, f.Attacker.Y), f.Attacker);
                    await ComputerGoesTo(goal, f.Attacker);
                }
                if (FightScenes)
                    await stage.Fight(f);
                else
                    await FightOnMap(f);
                break;
            case FightResultShown: break;
            case EventFight f: await FightOfScript(f); break;
            case SpellCast c: await Cast(c); break;
            case EventSpell c:                              // 0x06025CDC: the cursor shows who casts and at whom
                if (!Dark)
                {
                    await GoTo(new Cell(c.Caster[0].X, c.Caster[0].Y), Comfort);
                    await GoTo(c.Target, Comfort);
                    await Pace.Pictures(this, BeforeSpell);
                }
                _spells.Scenes = FightScenes;
                await _spells.Play(SpellShow.Of(Battle, c.Spell), c.Caster[0], c.Target, c.Hit);
                break;

            // the screen
            case PhaseBanner p:
                stage.Hud.ShowTurn();
                Sounds.MusicOfSide(p.Phase == Phase.Player ? Battle.Save.PlayerMusic : Battle.Save.EnemyMusic);
                Scene.CursorHidden = true;          // 0x06020020: behind the banners there is neither cursor nor command range
                await (p.Phase == Phase.Player ? stage.Hud.Banner($"TURN {p.Turn,3}", 18, BannerTime) : stage.Hud.Banner("ENEMY PHASE", 24, BannerTime));
                Scene.CursorHidden = false;
                await Pace.Pictures(this, ShowRange);
                break;
            case ChangeMap:
                stage.EachView(v => v.MapChanged());
                break;
            case ChangeTiles t: stage.EachView(v => v.TilesChanged(t.Cells)); break;
            case ChangeColours: break;                  // only the prologue has them: three maps a little darker
            case Camera { To: { } middle }:                     // 0x060245E0, FE: at once
                stage.View().Focus(new Vector2(middle.X + .5f, middle.Y + .5f));
                if (!Dark)
                    await Pace.Pictures(this, 4);
                break;
            case MoveCursor c:
                await GoTo(c.To, Comfort);
                break;
            case Freed f:                                   // 0x0602604C of Langrisser I
                await GoTo(new Cell(f.Member.X, f.Member.Y), Comfort);
                break;
            case HideCursor h:
                Scene.CursorHidden = h.Hidden;
                break;
            case Fade f: await Fade(f.ToBlack, f.Speed); break;
            case WhiteScreen w: await White(w.On, w.Frames * Pace.Picture); break;
            case DimLayer d: _dims = d.On; break;
            case StoryWindow w: OpenStory(w); break;
            case ShakeScreen: Sounds.Effect(Sounds.Quake); await Shake(); break;
            case Wait w:
                await Pace.Pictures(this, w.Frames);
                Sounds.Hush();                          // 0x0602767C
                break;
            case CursorFollow f: _follows = f.Follows; break;
            case RedrawUnits or Turn: break;

            case PlacesFound p: await Found(p); break;

            // what was gained
            case ItemGained i:
                await Message(Texts.Fill(Texts.System(49), Texts.Item(i.Item)), null);
                break;
            case ItemEquipped i:
                await Message("\n" + Texts.Fill(Texts.System(50), NameOf(i.Unit), Texts.Item(i.Item)), i.Unit, go: false);     // 0x060264B4: his face, one line lower
                break;
            case MoneyGained or ValueRaised: break;     // silent in the original (0x060279A8, 0x06027428): the script itself tells it
            case LevelUp l: await LevelUp(l); break;
            case AskClass q: await AskClass(q); break;
            case ClassChanged c: await ChangeShape(c.Unit[0]); break;
            case AskDiscard q: await AskDiscard(q); break;
            case ClearBanner:
                Sounds.Music(Sounds.MusicCleared);
                await FlyingLetters.Fly(stage.Hud, "SCENARIO", "CLEAR", 181);
                while (Sounds.MusicSounds && !Pace.Skipping)
                    await Pace.Frame(this);
                Sounds.Music(Sounds.MusicResult);
                break;
            case GameOver: await FlyingLetters.Fly(stage.Hud, "GAME", "OVER", 121); break;
            case Cleared: break;                        // the settlement is shown by the one who asked for the battle

            case Question { Answered: false } q:
                q.Answer = 0;
                Missing.Add(show.GetType().Name);
                break;
            case Music m:
                if (m.Now)
                {
                    Sounds.Music(m.Number);
                    if (!Dark)
                        await Pace.Pictures(this, AfterMusic);
                }
                break;
            case Sound s: Sounds.Effect(s.Number); break;
            case Voice v:
                Sounds.Voice(v.Number);
                if (v.WaitForEnd)
                    await HearOut();
                break;
            case Movie m: await Movies.Play(this, m.Number); break;
            default:                                    // scenes of later scenarios
                Missing.Add(show.GetType().Name);
                break;
        }
    }

    /// <summary>0x060236F8, 0x0601612C: a new piece has a moment for itself; while the disc is read the original even stands still for longer.</summary>
    const int AfterMusic = 22;

    /// <summary>0x06013504: until the voice is over; the button that takes back breaks it off.</summary>
    async Task HearOut()
    {
        double left = Sounds.IsCut ? TalkWindow.CutAfter : double.PositiveInfinity;
        for (bool held = true; Sounds.Speaking && left > 0; held = Pace.Hurries)
        {
            if (!held && Pace.Hurries && !Sounds.IsCut)
            {
                Sounds.Hush();
                return;
            }
            await Pace.Frame(this);
            left -= GetProcessDeltaTime();
        }
        if (left <= 0)
        {
            Sounds.Hush();
            return;
        }
        await Pace.Seconds(this, TalkWindow.AfterVoice);
    }

    string NameOf(Unit u) => Texts.Name(u.Id);
    string Particle(Unit u, string closed, string open) => Texts.Particle(NameOf(u), closed, open);

    /// <summary>One after the other the view goes to what was found, then back.</summary>
    async Task Found(PlacesFound found)
    {
        const double look = .9;
        Sounds.Effect(Sounds.Appearing);
        Scene.Secrets = found.Places;
        foreach (var place in found.Places)
        {
            await GoTo(place, Comfort);
            await Pace.Seconds(this, look);
        }
        await CursorTo(new Cell(found.By.X, found.By.Y));
    }

    /// <summary>A message of the game in the window for talking, which waits for a button; the portrait does not speak (0x06042150).</summary>
    async Task Message(string text, Unit? about, bool go = true)
    {
        const int linesPerPage = 4;
        if (go && about is { OnMap: true })
            await GoTo(new Cell(about[0].X, about[0].Y), Comfort, rest: 0);
        var who = new Speaker(about, 0, about == null ? 0 : about.Face << 8 | about.SmallFace, SpeakerColour.Player, null);
        foreach (var page in text.Split('\n').Chunk(linesPerPage))
            await stage.Talk.Page(Battle.Save.Scenario, who, "", string.Join("\n", page), still: true);
        await stage.Talk.End();
    }

    // ------------------------------------------------------------ talking

    /// <summary>
    /// 0x060247E4: before the window opens the cursor walks to whoever speaks and the view goes with it. The original keeps
    /// him inside the middle of its small screen; here he comes close to the middle of what the window leaves free.
    /// </summary>
    async Task Talk(Speaker who, int text, IReadOnlyList<int>? voices = null, bool asks = false)
    {
        if (who.At is { } at)
        {
            const float up = (TalkWindow.Covered - StatusBar.Height) / 2;
            stage.Talk.Close();
            if (_follows)
                await GoTo(at, TalkComfort, up);
            else
            {                           // nobody waits for the view; but the speaker is always seen above the window
                Scene.Cursor = at;
                Glide(at, TalkComfort, up);
            }
            if (!Dark)
                await Pace.Pictures(this, BeforeTalk);
        }
        int n = 0;
        var pages = Texts.Pages("dialogue", text).ToList();
        foreach (var page in pages)
        {
            if (voices != null && n < voices.Count)
                Sounds.Voice(voices[n]);
            // every page begins with the name (the user's wish, 2026-12-25); in the original only the first does
            await stage.Talk.Page(Battle.Save.Scenario, who, Texts.Name(who.Id), page, voiced: Sounds.Speaking, asks: asks && n == pages.Count - 1);
            n++;
            Sounds.Hush();
        }
        if (!asks)
            await stage.Talk.End();
    }

    /// <summary>0x060247E4.</summary>
    const int BeforeTalk = 2;

    // ------------------------------------------------------------ the view

    /// <summary>The cursor walks to a cell; the view goes along so that the cell ends near its middle, or as much higher as `up` says.</summary>
    async Task GoTo(Cell to, Vector2 comfort, float up = 0, double rest = CursorRest)
    {
        if (!_follows)
        {
            Scene.Cursor = to;          // 0x0601D90C: at once, and the view stays
            return;
        }
        var view = stage.View();
        var (from, goal) = ViewOf(to, comfort, up);
        var start = Scene.Cursor ?? new Cell((int)from.X, (int)from.Y);
        int cells = Math.Max(Math.Abs(to.X - start.X), Math.Abs(to.Y - start.Y));
        double time = Pace.Hurries ? 0 : Math.Max(cells * CursorTime, goal == from ? 0 : (goal - from).Length() * .025);
        await Animate(time, t =>
        {
            int done = (int)(t * cells);
            Scene.Cursor = new Cell(start.X + Math.Clamp(to.X - start.X, -done, done), start.Y + Math.Clamp(to.Y - start.Y, -done, done));
            if (goal != from)
                view.Focus(from.Lerp(goal, Mathf.SmoothStep(0, 1, t)), beyond: up > 0);
        });
        Scene.Cursor = to;
        if (cells > 0)
            await Pace.Seconds(this, rest);
    }

    /// <summary>The middle of the view as it is and as it has to be so that a cell is seen well.</summary>
    (Vector2 From, Vector2 Goal) ViewOf(Cell to, Vector2 comfort, float up)
    {
        _glides++;
        var view = stage.View();
        var from = view.Center;
        var goal = new Vector2(to.X + .5f, to.Y + .5f + up / view.Row);
        var off = goal - from;
        bool covered = up > 0 && view.PointOf(new Vector2(to.X, to.Y)).X < TalkWindow.BesideFace(GetViewport().GetVisibleRect().Size.X) - 20;
        bool near = !covered && Math.Abs(off.X) <= comfort.X && Math.Abs(off.Y) <= comfort.Y && (up > 0 || Seen(to) && view.Inside(from, false).DistanceTo(from) < .01f);      // after a talk at the edge it comes back
        return (from, near ? from : view.Inside(goal, beyond: up > 0));
    }

    int _glides;

    /// <summary>The view goes there while everything else goes on, until something else moves it.</summary>
    async void Glide(Cell to, Vector2 comfort, float up)
    {
        var view = stage.View();
        var (from, goal) = ViewOf(to, comfort, up);
        int mine = _glides;
        if (goal != from)
            await Animate(Math.Clamp((goal - from).Length() * .025, .12, .5), t =>
            {
                if (mine == _glides)
                    view.Focus(from.Lerp(goal, Mathf.SmoothStep(0, 1, t)), beyond: up > 0);
            });
    }

    Task ComputerGoesTo(Cell to, Member acting) => ThenRest(GoTo(to, Comfort), ComputersLook(acting));

    async Task ThenRest(Task way, int pictures)
    {
        await way;
        await Pace.Pictures(this, pictures);
    }

    /// <summary>Command 3D: whether the view goes along with the cursor.</summary>
    bool _follows = true;
    /// <summary>Nobody sees anything: what is prepared behind it takes no time.</summary>
    bool Dark => stage.Curtain.Visible && stage.Curtain.Color == Colors.Black;

    bool Seen(Cell c) => stage.View().Beyond(c, GetViewport().GetVisibleRect().Size).Length() < 1;

    /// <summary>The player's cursor jumps to somebody.</summary>
    public Task CursorTo(Cell to) => GoTo(to, Comfort, rest: 0);

    public async Task LookAt(Cell? to, bool always = false)
    {
        if (to is not { } c)
            return;
        _glides++;
        var (from, goal) = (stage.View().Center, new Vector2(c.X + .5f, c.Y + .5f));
        var off = goal - from;
        if (!always && Math.Abs(off.X) <= Comfort.X && Math.Abs(off.Y) <= Comfort.Y && Seen(c))
            return;
        double time = Dark ? 0 : Math.Clamp(off.Length() * .025, .12, .5);
        await Animate(time, t => stage.View().Focus(from.Lerp(goal, Mathf.SmoothStep(0, 1, t))));
    }

    /// <summary>Calls `draw` with 0 to 1 over some time.</summary>
    Task Animate(double seconds, Action<float> draw) => Pace.Over(this, seconds, draw);

    /// <summary>0x06012A48, 0x06012B28: eight pictures for each step of `speed` and a little more.</summary>
    public async Task Fade(bool toBlack, int speed)
    {
        double seconds = 8 * speed * Pace.Picture;
        const float half = 127 / 255f;
        var curtain = stage.Curtain;
        curtain.Visible = true;
        stage.EachView(v => v.Dim(_dims ? half : 0));       // 0x06012A48: seen only as long as the brightness changes
        await Animate(seconds, t => curtain.Color = Colors.Black with { A = toBlack ? t : 1 - t });
        curtain.Visible = toBlack;
        if (toBlack)
        {
            _story?.QueueFree();
            _story = null;
        }
        await Pace.Pictures(this, toBlack ? 2 : 1);
    }

    bool _dims;
    StoryWords? _story;

    void OpenStory(StoryWindow window)
    {
        _story?.QueueFree();
        _story = new StoryWords([.. Enumerable.Range(window.FirstText + 1, StoryWords.Lines).Select(l => Texts.Told(l, window.TotalTurns))]);
        Scene.CursorHidden = true;
        stage.Talk.AddSibling(_story);
    }

    async Task White(bool on, double seconds)
    {
        stage.Curtain.Visible = on;
        stage.Curtain.Color = Colors.White;
        await Pace.Seconds(this, seconds);
    }

    /// <summary>0x06049190, which gives these places one after the other, a picture each: wider up to eleven dots, then less and less.</summary>
    static readonly int[] Quake = [.. Swings().SelectMany(s => s)];

    static IEnumerable<IEnumerable<int>> Swings()
    {
        yield return [4, 6, 8, -1, -3, -5, -7, -9, 1, 3, 5, 7, 9, 10, -1, -3, -5, -7, -9, -11];
        for (int far = 9; far > 0; far--)
        {
            yield return Enumerable.Range(1, far);
            yield return Enumerable.Range(1, far + 1).Select(n => -n);
        }
        yield return [1];
    }

    async Task Shake()
    {
        await Animate(Quake.Length * Pace.Picture, t => Scene.Shake = new Vector2(Quake[Math.Min((int)(t * Quake.Length), Quake.Length - 1)], 0));
        Scene.Shake = Vector2.Zero;
    }

    // ------------------------------------------------------------ figures

    /// <summary>0x0601CB8C: the cursor goes there and one figure after the other stands on the map; nobody waits while it is dark.</summary>
    async Task Enter(Unit unit, IReadOnlyList<Member> members)
    {
        if (members.Count == 0)
            return;
        bool dark = stage.Curtain.Visible;
        const int commander = 8, soldier = 5;
        foreach (var m in members)
            Scene.Poses[m] = new Pose { Hidden = true };
        if (!dark && !members[0].IsCommander)
            Sounds.Effect(Sounds.Appearing);
        await GoTo(new Cell(unit[0].X, unit[0].Y), Comfort, rest: 0);
        if (!dark && !members[0].IsCommander && unit[0].Alive)
            await Pace.Pictures(this, commander);       // he has his moment although he stands there already
        foreach (var m in members)
        {
            Scene.Poses.Remove(m);
            if (!dark)
                await Pace.Pictures(this, m.IsCommander ? commander : soldier);
        }
    }

    async Task Flash(IReadOnlyList<Member> members)
    {
        foreach (var m in members)
            Scene.Poses[m] = new Pose { Flash = 1 };
        await Animate(.3, t =>
        {
            foreach (var m in members)
                Scene.Poses[m].Flash = 1 - t;
        });
        foreach (var m in members)
            Scene.Poses.Remove(m);
    }

    /// <summary>Command 0E: the cursor goes there and one figure after the other is gone.</summary>
    async Task Vanish(IReadOnlyList<Member> members)
    {
        const int each = 11;
        var seen = members.Where(m => m.X != 255 && m.Exists).ToList();
        if (seen.Count == 0)
            return;
        foreach (var m in seen)
            Scene.Poses[m] = new Pose { StillThere = true };
        await GoTo(new Cell(seen[0].X, seen[0].Y), Comfort, rest: 0);
        foreach (var m in seen)
        {
            Scene.Poses.Remove(m);
            if (!stage.Curtain.Visible)
                await Pace.Pictures(this, each);
        }
    }

    /// <summary>0x0601D0B8: the fallen explode one after the other, each picture staying for four of the screen's.</summary>
    async Task Explode(IReadOnlyList<Member> members)
    {
        const int apart = 10, before = 4, perStep = 4, steps = 6, gone = 4;
        var seen = members.Where(m => m.X != 255 && m.Exists).ToList();
        if (seen.Count == 0)
            return;
        await LookAt(new Cell(seen[0].X, seen[0].Y));
        foreach (var m in seen)
            Scene.Poses[m] = new Pose { StillThere = true };
        var shown = new Overlay.Sprite?[seen.Count];
        int[] stepOf = [.. seen.Select(_ => -1)];
        int all = before + apart * (seen.Count - 1) + perStep * steps + 1;
        await Animate(all * Pace.Picture, t =>
        {
            for (int i = 0; i < seen.Count; i++)
            {
                int age = (int)(t * all) - before - apart * i, step = age < 0 ? -1 : Math.Min(age / perStep, steps);
                if (step == stepOf[i])
                    continue;
                if (stepOf[i] < 0)
                    Sounds.Effect(Sounds.Fallen);
                stepOf[i] = step;
                if (step >= gone)
                    Scene.Poses[seen[i]].Hidden = true;
                Swap(ref shown[i], step == steps ? null : step == 0 ? MapPicture("ball", new Vector2(3, 2), seen[i])
                    : MapPicture("explosion", new Vector2(-5, -6), seen[i], step - 1));
            }
        });
        foreach (var m in seen)
            Scene.Poses.Remove(m);
    }

    void Swap(ref Overlay.Sprite? shown, Overlay.Sprite? next)
    {
        if (shown != null)
            stage.Overlay.Sprites.Remove(shown);
        if (next != null)
            stage.Overlay.Sprites.Add(next);
        shown = next;
    }

    /// <summary>One of the original's small pictures over the map (data/screen); they are square where there are several.</summary>
    Overlay.Sprite MapPicture(string name, Vector2 corner, Member at, int number = -1)
    {
        var sheet = Assets.Texture($"screen/{name}.png");
        int side = sheet.GetHeight();
        Texture2D picture = number < 0 ? sheet : new AtlasTexture { Atlas = sheet, Region = new Rect2(number * side, 0, side, side) };
        return new Overlay.Sprite(picture, Scene.PlaceOf(at), corner);
    }

    public async Task Walk(Member m, Cell from, IReadOnlyList<Cell> way, bool story = false)
    {
        var points = way.Prepend(from).Where((c, i) => i == 0 || i > 0).ToList();
        if (points.Count > 1 && points[0] == points[1])
            points.RemoveAt(0);
        if (points.Count < 2)
        {
            Scene.Poses.Remove(m);
            return;
        }
        var pose = Scene.Poses[m] = new Pose { Cell = new(points[0].X, points[0].Y) };
        int steps = points.Count - 1;
        int strides = story ? StoryStrides : Strides;
        await Animate(steps * (story ? StoryCellTime : CellTime), t =>
        {
            float at = Math.Min(t * steps, steps - .0001f);
            int i = (int)at;
            Vector2 a = new(points[i].X, points[i].Y), b = new(points[i + 1].X, points[i + 1].Y);
            // from dot to dot, not between them
            float part = MathF.Floor((at - i) * DotsPerCell) / DotsPerCell;
            (pose.Cell, pose.Facing, pose.Foot) = (a.Lerp(b, part), Direction(b - a), (int)(at * strides) % 2);
        });
        Scene.Poses.Remove(m);
        await Pace.Seconds(this, WalkRest);
    }

    static Facing Direction(Vector2 d) => Math.Abs(d.X) > Math.Abs(d.Y) ? d.X < 0 ? Facing.Left : Facing.Right : d.Y < 0 ? Facing.Up : Facing.Down;

    /// <summary>0x06022704: a green ring rises around everybody who gets HP back, then it sparkles.</summary>
    async Task Recover(Recovered r)
    {
        var members = r.Members;
        const int perStep = 6, rings = 5, steps = 9, better = 7;
        const int before = 3;
        int after = r.Rested ? 6 : 1;
        if (members.Count == 0)
            return;
        var shown = new Overlay.Sprite?[members.Count];
        for (int i = 0; i < members.Count; i++)
            Scene.HpBefore[members[i]] = r.HpBefore[i];
        int last = -1;
        await Pace.Pictures(this, before);
        await Animate(perStep * steps * Pace.Picture, t =>
        {
            int step = (int)(t * steps);
            if (step == last)
                return;
            last = step;
            if (step >= better)
                Scene.HpBefore.Clear();
            for (int i = 0; i < members.Count; i++)
                Swap(ref shown[i], step == steps ? null : step < rings ? MapPicture($"heal{step}", new Vector2(-1, -2), members[i])
                    : MapPicture("sparkle", new Vector2(3, 2), members[i]));
        });
        await Pace.Pictures(this, after);
    }

    // ------------------------------------------------------------ fights and spells

    /// <summary>0x060381D0 without the fight's own screen: the HP beside the figures go down as the blows fall.</summary>
    async Task FightOnMap(FightScene f)
    {
        const int every = 16;                               // steps between two looks at the HP when nobody strikes
        const double rest = Pace.Picture;
        var fight = f.Fight;
        FightSound? last = null;
        int lost = 0;
        while (!fight.Over && fight.Time < Fight.DefaultStepLimit)
        {
            fight.Step();
            bool clash = fight.Noises.Any(n => n.Sound == FightSound.Clash), fell = fight.Noises.Any(n => n.Sound == FightSound.Scream);
            foreach (var noise in fight.Noises.Where(n => n.Sound != FightSound.Scream))
                last = noise.Sound;
            int now = fight.Attacker.Lost + fight.Defender.Lost;
            bool strikes = clash || now > lost && !fell;
            lost = now;
            if (!strikes && fight.Time % every != 0)
                continue;
            if (clash)
                Sounds.Effect(Sounds.Blade);
            else if (strikes && last is { } sound and not (FightSound.Thunder or FightSound.Laser))
                Sounds.Effect((int)sound);
            Scene.HpBefore[f.Attacker] = Math.Max(0, f.Attacker.Hp - fight.Attacker.Lost);
            Scene.HpBefore[f.Defender] = Math.Max(0, f.Defender.Hp - fight.Defender.Lost);
            await Pace.Seconds(this, rest);
        }
        await Pace.Seconds(this, rest);
        Scene.HpBefore.Clear();
        Sounds.Silence();
    }

    async Task FightOfScript(EventFight f)
    {
        var fight = Combat.Begin(Battle, f.Attacker, f.Defender, animation: true);
        if (FightScenes)
            await stage.Fight(new FightScene(f.Attacker, f.Defender, fight), story: true);
        else
            await FightOnMap(new FightScene(f.Attacker, f.Defender, fight));
        var result = fight.Play();
        f.HpAfter = (Math.Max(0, f.Attacker.Hp - result.AttackerLost), Math.Max(0, f.Defender.Hp - result.DefenderLost));
    }

    async Task Cast(SpellCast c)
    {
        const int players = 6;
        foreach (var h in c.Hits)
            Scene.HpBefore[h.Target] = h.HpBefore;
        await GoTo(c.At, Comfort);
        await Pace.Pictures(this, c.Caster.Unit.Side == 1 ? players : BeforeSpell);
        _spells.Scenes = FightScenes;
        Sounds.Call(c.Spell, c.Caster);
        await _spells.Play(SpellShow.Of(Battle, c.Spell), c.Caster, c.At, [.. c.Hits.Select(h => h.Target)], SidesBefore(c));
        stage.EachView(v => v.TilesChanged(c.Broken));         // 0x0601A328, when the effect is over
        Sounds.Silence();
        Scene.HpBefore.Clear();
        foreach (var h in c.Hits)
            TellEffect(c.Spell, h);
    }

    /// <summary>0x060187B8 to 0x06018C48: once a spell that changes a state is over, a sound and a sign say what became of it.</summary>
    void TellEffect(int spell, SpellHit h)
    {
        const int withstood = 21, weaker = 22, changed = 51;
        int sound = (spell, h.Withstood, h.Worked) switch
        {
            (Spells.Sleep or Spells.Mute, true, _) => withstood,
            (Spells.Stone, true, _) when Battle.Tables.IsFirst => withstood,
            (Spells.Mute or Spells.Quick or Spells.Resist, false, true) => changed,
            (Spells.Decline, _, true) => weaker,
            _ => -1,
        };
        if (sound >= 0)
            Sounds.Effect(sound);
        if (h.Withstood)
            ShowSign("missed", 120, h.Target, _ => new Vector2(-1, -2));
        else if (spell == Spells.Sleep && h.Worked)
            ShowSign("asleep", 112, h.Target, t => new Vector2(7, -2 + Rising(t / 2)));

        // 0x06017F9C: a letter that rises a dot every two pictures, three times
        static int Rising(int step) => step < 8 ? -step : step < 32 ? 24 - step : 48 - step;
    }

    /// <summary>A sign of the original's over somebody, while everything goes on.</summary>
    async void ShowSign(string picture, int pictures, Member at, Func<int, Vector2> corner)
    {
        if (Pace.Skipping || !File.Exists(Assets.File($"screen/{picture}.png")))
            return;
        Overlay.Sprite? shown = null;
        var (sheet, place) = (Assets.Texture($"screen/{picture}.png"), Scene.PlaceOf(at));
        await Animate(pictures * Pace.Picture, t => Swap(ref shown, new Overlay.Sprite(sheet, place, corner((int)(t * pictures)))));
        Swap(ref shown, null);
    }

    /// <summary>Between the cursor's way and a spell that nobody has aimed by hand.</summary>
    const int BeforeSpell = 11;

    /// <summary>What the panel says about caster and target, with their values from before the spell.</summary>
    (PanelSide, PanelSide?) SidesBefore(SpellCast c)
    {
        var now = c.Hits.Select(h => (h.Target.State, h.Target.Unit.Status)).ToList();
        foreach (var h in c.Hits)
            (h.Target.State, h.Target.Unit.Status) = (h.State, h.Status);
        var target = Spells.IsAreaSpell(Battle, c.Spell) ? null : c.Hits.Select(h => h.Target).FirstOrDefault(m => new Cell(m.X, m.Y) == c.At);
        var sides = (_spells.SideOf(c.Caster), target == null ? null : _spells.SideOf(target));
        foreach (var (h, was) in c.Hits.Zip(now).Reverse())
            (h.Target.State, h.Target.Unit.Status) = was;
        return sides;
    }

    /// <summary>0x06022354: after the scene a monster rises beside whoever called it.</summary>
    async Task Call(Member monster)
    {
        const int before = 8;
        var at = new Cell(monster.X, monster.Y);
        Scene.Poses[monster] = new Pose { Hidden = true };
        await LookAt(at);
        await Pace.Pictures(this, before);
        _spells.Scenes = FightScenes;
        await _spells.Play(SpellShow.Summon, monster.Unit[0], at, [monster]);
        Sounds.Silence();
    }

    /// <summary>0x06025EB0.</summary>
    async Task CarryAway(Teleport t)
    {
        bool comes = t.Kind == TeleportKind.Appear;
        var (whom, who) = (SpellPictures.Those(t.Target), (comes ? t.Target : t.Caster)[0]);
        foreach (var m in whom)
            Scene.Poses[m] = new Pose { Hidden = comes, StillThere = true };
        await GoTo(new Cell(who.X, who.Y), Comfort);
        await Pace.Pictures(this, BeforeSpell);
        _spells.Scenes = FightScenes;
        if (!comes)
            await _spells.Play(SpellShow.Vanish, t.Caster[0], new Cell(t.Target[0].X, t.Target[0].Y), whom);
        else                                                     // after a move Arrived follows
            await _spells.Arrive(t.Caster[0], t.Target);
        Sounds.Silence();
    }

    /// <summary>The player's Teleport: the unit is gone before it is asked where to.</summary>
    public async Task Depart(Member caster, Unit sent)
    {
        _spells.Scenes = FightScenes;
        Sounds.Call(Spells.Teleport, caster);
        await _spells.Depart(caster, sent);
    }

    public void TakeBack(Unit sent) => _spells.TakeBack(sent);

    // ------------------------------------------------------------ gains

    /// <summary>0x06042150.</summary>
    Task LevelUp(LevelUp l)
    {
        const int name = 52, raised = 53, values = 54, one = 57, learned = 51;
        var lines = new List<string> { Texts.Fill(Texts.System(name), NameOf(l.Unit)), Texts.System(raised) };
        int[] gains = [l.At, l.Df, l.Mp];
        for (int i = 0; i < gains.Length; i++)
            if (gains[i] != 0)
                lines.Add($"{Texts.System(values + i)} {(gains[i] <= 2 ? Texts.System(one + gains[i] - 1) : Texts.System(one + 2))}");
        lines.AddRange(l.Spells.Select(Texts.Learned).Select(s => Texts.Fill("[name]" + Texts.System(learned), s)));
        return Message(string.Join("\n", lines), l.Unit);
    }

    /// <summary>0x06042C64, 0x06042AA4: the choice is only good once it has been confirmed.</summary>
    async Task AskClass(AskClass q)
    {
        const int intoClass = 74;
        await GoTo(new Cell(q.Unit[0].X, q.Unit[0].Y), Comfort, rest: 0);
        if (Pace.Automatic && !Pace.Held)
        {
            q.Answer = Windows.Automatic?.Invoke("", [.. q.Classes.Select(c => new Choice(Texts.Class(c)))]) ?? 0;
            return;
        }
        var windows = new ClassChange(Battle, q, Scene.Figures, Texts);
        stage.Windows.AddChild(windows);
        await windows.Notice();
        int row = 0;
        do
        {
            row = await windows.Choose(row);
            string cls = Texts.Class(q.Classes[row]), text = $"{NameOf(q.Unit)}{Particle(q.Unit, "은", "는")}\n{Texts.Fill("[name]" + Texts.System(intoClass), cls)}";
            var who = new Speaker(q.Unit, 0, q.Unit.Face << 8 | q.Unit.SmallFace, SpeakerColour.Player, null);
            windows.Visible = false;
            await stage.Talk.Page(Battle.Save.Scenario, who, "", text, still: true, asks: true);
        }
        while (await AgreesNot());
        windows.QueueFree();
        q.Answer = row;

        async Task<bool> AgreesNot()
        {
            bool no = await OrderWindows.AskYesNo(stage.Windows, Texts, stage.Talk) != 0;
            stage.Talk.Close();
            windows.Visible = true;
            return no;
        }
    }

    /// <summary>0x0604256C: he is gone for a moment and stands there in his new shape.</summary>
    async Task ChangeShape(Member m)
    {
        Scene.Poses[m] = new Pose { Hidden = true };
        await Pace.Pictures(this, 3);
        Scene.Poses.Remove(m);
        await Pace.Pictures(this, 5);
    }

    async Task AskDiscard(AskDiscard q)
    {
        if (Pace.Automatic && !Pace.Held)
        {
            q.Answer = 0;
            return;
        }
        var windows = new DiscardScreen(Battle, q, Texts);
        stage.Windows.AddChild(windows);
        q.Answer = await windows.Run();
        windows.QueueFree();
    }
}
