using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Shows spells on the map: <see cref="SpellShow"/> says what the original does, <see cref="SpellLayer"/> draws it.</summary>
public sealed class SpellPictures(Theatre stage)
{
    const double PicturesPerSecond = 60;
    /// <summary>Silences a sound of the menu, nothing to be heard.</summary>
    public const int StopSound = 26;

    /// <summary>A moment of the spell, with what the show had lit and taken away by then.</summary>
    readonly record struct Moment(SpellPicture Picture, bool AreaShown, IReadOnlyList<Member> Gone, int Risen);

    SpellLayer? _layer;
    SpellLights? _lights;
    /// <summary>For films that are to be compared: the same chances every time.</summary>
    public static int? Seed { get; set; }
    public static int NextSeed => Seed ?? Random.Shared.Next(1 << 16);
    SpellSceneScreen? _scene;

    /// <summary>Whether the caster is shown on the stage first; null = as the player has set it for fights.</summary>
    public bool? Scenes { get; set; }

    MapScene Map => stage.Scene;

    /// <summary>
    /// The rules have already worked out the spell; those who fell are still there until it has been seen.
    /// </summary>
    /// <param name="sides">Caster and target as they were before the spell; without them as they are now.</param>
    public async Task Play(int spell, Member caster, Cell at, IReadOnlyList<Member> hit, (PanelSide Caster, PanelSide? Target)? sides = null)
    {
        var poses = hit.Distinct().ToDictionary(m => m, _ => new Pose { StillThere = true, Hidden = spell is SpellShow.Summon or SpellShow.Appear });
        foreach (var (m, p) in poses)
            Map.Poses[m] = p;
        var aimed = Aimed(spell) ? hit.FirstOrDefault(m => (m.X, m.Y) == (at.X, at.Y)) ?? Map.Battle.At(at) : null;
        // whoever carries himself away in the story does so without a scene (0x06046CB0)
        if (spell != SpellShow.Appear && (spell != SpellShow.Vanish || aimed != null && aimed.Unit != caster.Unit))
            await Scene(spell == SpellShow.Vanish ? Spells.Teleport : spell, caster, aimed, sides);
        await OnMap(spell, caster, at, hit, poses);
        foreach (var m in poses.Keys)
            Map.Poses.Remove(m);
    }

    /// <summary>0x060465E4: the unit is gone at once; where to is only asked afterwards.</summary>
    public async Task Depart(Member caster, Unit sent)
    {
        await Scene(Spells.Teleport, caster, sent[0], null);
        var members = Those(sent);
        var poses = members.ToDictionary(m => m, _ => new Pose());
        foreach (var (m, p) in poses)
            Map.Poses[m] = p;
        await OnMap(SpellShow.Vanish, caster, new Cell(sent[0].X, sent[0].Y), members, poses);
    }

    /// <summary>It was not sent after all.</summary>
    public void TakeBack(Unit sent)
    {
        foreach (var m in sent.All)
            Map.Poses.Remove(m);
    }

    public Task Arrive(Member caster, Unit sent) => Play(SpellShow.Appear, caster, new Cell(sent[0].X, sent[0].Y), Those(sent));

    /// <summary>Whoever of a unit is seen when it is carried away; the rules may already have taken it off the map.</summary>
    public static IReadOnlyList<Member> Those(Unit u) => [.. u.All.Where(m => m.Exists && m.X != 255 && (m.Alive || m.IsCommander))];

    /// <summary>The spell is meant for one unit, which is then seen in the panel (0x06070ED9).</summary>
    bool Aimed(int spell) => spell == SpellShow.Petrify ? !Spells.IsAreaSpell(Map.Battle, Spells.Stone) : spell >= Spells.Count || !Spells.IsAreaSpell(Map.Battle, spell);

    async Task Scene(int spell, Member caster, Member? aimed, (PanelSide Caster, PanelSide? Target)? sides)
    {
        if (!(Scenes ?? Settings.Now.FightScenes))
            return;
        if (_scene == null)
        {
            stage.Fights.AddSibling(_scene = new SpellSceneScreen(Map.Battle.Tables, Map.Figures, stage.Texts));
            stage.Fights.TreeExiting += _scene.QueueFree;
        }
        var place = spell == SpellShow.Summon ? new Cell(caster.X, caster.Y) : (Cell?)null;     // the monster is not on the map yet
        await _scene.Play(Map.Battle, spell, caster, aimed, sides ?? (SideOf(caster), aimed == null ? null : SideOf(aimed, place)));
    }

    public PanelSide SideOf(Member m, Cell? place = null) => PanelSide.Of(Map.Battle, m, Map.HpOf(m), place);

    async Task OnMap(int spell, Member caster, Cell at, IReadOnlyList<Member> hit, Dictionary<Member, Pose> poses)
    {
        var battle = Map.Battle;
        var moments = MomentsOf(battle, spell, caster, at, hit);
        if (_layer == null)
        {
            stage.Overlay.AddChild(_layer = new SpellLayer(battle.Tables, Place));
            stage.Overlay.AddChild(_lights = new SpellLights(MiddleOf, () => stage.View().DotSize) { DrawPieces = _layer.DrawOn });
            _lights.Changed = () => (Map.Shines, Map.Gloom) = (_lights.Shines, _lights.Gloom);
        }
        bool lit = Settings.Now.SpellLights && stage.View() is StageView;       // the Saturn's own picture stays as it was
        if (lit)
            _lights!.Begin(spell, onStage: false);

        Map.Casting = true;
        double time = 0;
        for (int shown = -1; shown < moments.Count;)
        {
            int now = (int)(time * PicturesPerSecond);
            for (int i = shown + 1; lit && i <= now && i < moments.Count; i++)
                _lights!.Step(moments[i].Picture);
            for (int i = shown + 1; i <= now && i < moments.Count; i++)     // a slow computer leaves out pictures, never sounds
                foreach (int s in moments[i].Picture.Sounds.Where(s => s != StopSound))
                    Sounds.Effect(s);
            if (now >= moments.Count)
                break;
            if (now != shown)
                Show(spell, battle, caster, at, moments[now], shown < 0 ? null : moments[shown], poses);
            shown = now;
            await Pace.Frame(stage.Overlay);
            time += stage.Overlay.GetProcessDeltaTime() * (Pace.Skipping ? 8 : 1);
        }
        _layer.Clear();
        if (lit)
            _lights!.End();
        (Map.Casting, Map.Struck, Map.Shake, Map.Tint) = (false, null, default, default);
        foreach (var (m, p) in poses)
            p.Hidden = moments[^1].Gone.Contains(m);
    }

    /// <summary>While the screen shakes, the pieces stay where they are and the map moves behind them.</summary>
    (Vector2, float) Place(SpellPiece p)
    {
        var (middle, dot) = SpellLayer.OnMap(stage.View(), p);
        return (middle + Map.Shake * dot, dot);
    }

    /// <summary>Where the middle of a cell's 24 dots is seen, as for the pieces.</summary>
    Vector2 MiddleOf(Vector2 cell)
    {
        const int feet = 11;
        var view = stage.View();
        return view.PointOf(cell) + (Map.Shake - new Vector2(0, feet)) * view.DotSize;
    }

    void Show(int spell, Battle battle, Member caster, Cell at, Moment now, Moment? before, Dictionary<Member, Pose> poses)
    {
        var picture = now.Picture;
        _layer!.Show(spell, picture);
        (Map.Shake, Map.Tint) = (new Vector2(picture.ShakeX, picture.ShakeY), new Vector3(picture.Tint.R, picture.Tint.G, picture.Tint.B) / 255);
        if (now.AreaShown != (before?.AreaShown ?? false))
            Map.Struck = now.AreaShown ? [.. AreaOf(battle, spell, caster, at)] : null;
        foreach (var (m, p) in poses)
        {
            p.Hidden = now.Gone.Contains(m) || spell == SpellShow.Summon && now.Risen == 0;
            if (spell == SpellShow.Summon)
                p.Risen = now.Risen;
        }
    }

    static List<Moment> MomentsOf(Battle battle, int spell, Member caster, Cell at, IReadOnlyList<Member> hit)
    {
        var fallen = hit.Where(m => m.Has(MemberState.Fallen)).ToList();
        var away = hit.Select(m => m.Unit).Distinct().Where(u => (u.Status & UnitStatus.OffMap) != 0).ToList();
        foreach (var m in fallen)
            m.Set(MemberState.Fallen, false);
        foreach (var u in away)
            u.Status &= ~UnitStatus.OffMap;
        // numbers of its own, so that looking at a spell does not change the game
        var show = new SpellShow(battle, spell, caster, at, new Rng(NextSeed));
        var moments = show.Play().Select(p => new Moment(p, show.AreaShown, [.. show.Gone], show.Risen)).ToList();
        foreach (var m in fallen)
            m.Set(MemberState.Fallen);
        foreach (var u in away)
            u.Status |= UnitStatus.OffMap;
        return moments;
    }

    static IEnumerable<Cell> AreaOf(Battle battle, int spell, Member caster, Cell at)
    {
        int radius = Spells.Radius(battle, spell, caster);
        return Enumerable.Range(0, battle.Ground.Height).SelectMany(y => Enumerable.Range(0, battle.Ground.Width).Select(x => new Cell(x, y)))
            .Where(c => c.Distance(at) < radius);
    }
}
