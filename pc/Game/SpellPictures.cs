using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>Shows spells on the map: <see cref="SpellShow"/> says what the original does, <see cref="SpellLayer"/> draws it.</summary>
public sealed class SpellPictures(Theatre stage)
{
    const double PicturesPerSecond = 60;
    /// <summary>Silences a sound of the menu, nothing to be heard.</summary>
    const int StopSound = 26;

    /// <summary>A moment of the spell, with what the show had lit and taken away by then.</summary>
    readonly record struct Moment(SpellPicture Picture, bool AreaShown, IReadOnlyList<Member> Gone);

    SpellLayer? _layer;
    SpellSceneScreen? _scene;

    /// <summary>Whether the caster is shown on the stage first; null = as the player has set it for fights.</summary>
    public bool? Scenes { get; set; }

    /// <summary>The rules have already worked out the spell; those who fell are still there until it has been seen.</summary>
    public async Task Play(int spell, Member caster, Cell at, IReadOnlyList<Member> hit)
    {
        if (!SpellShow.Knows(spell))                // the spells of later scenarios are still to come
        {
            Sounds.Effect(SoundOf(spell));
            await Pace.Seconds(stage.Overlay, .5);
            return;
        }
        var battle = stage.Scene.Battle;
        if (Scenes ?? Settings.Load().FightScenes)
        {
            if (_scene == null)
            {
                stage.Fights.AddSibling(_scene = new SpellSceneScreen(battle.Tables, stage.Scene.Figures, stage.Texts));
                stage.Fights.TreeExiting += _scene.QueueFree;
            }
            await _scene.Play(battle, spell, caster);
        }
        var moments = MomentsOf(battle, spell, caster, at, hit);
        var poses = hit.Distinct().ToDictionary(m => m, _ => new Pose { StillThere = true });
        foreach (var (m, p) in poses)
            stage.Scene.Poses[m] = p;
        if (_layer == null)
            stage.Overlay.AddChild(_layer = new SpellLayer(p => SpellLayer.OnMap(stage.View(), p)));

        stage.Overlay.NoBadges = true;
        double time = 0;
        for (int shown = -1; shown < moments.Count;)
        {
            int now = (int)(time * PicturesPerSecond);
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
        stage.Overlay.NoBadges = false;
        stage.Scene.SetMark(Mark.Attack, null);
        foreach (var m in poses.Keys)
            stage.Scene.Poses.Remove(m);
    }

    void Show(int spell, Battle battle, Member caster, Cell at, Moment now, Moment? before, Dictionary<Member, Pose> poses)
    {
        _layer!.Show(spell, now.Picture);
        if (now.AreaShown != (before?.AreaShown ?? false))
            stage.Scene.SetMark(Mark.Attack, now.AreaShown ? AreaOf(battle, spell, caster, at) : null);
        foreach (var m in now.Gone)
            if (poses.TryGetValue(m, out var p))
                p.Hidden = true;
    }

    static List<Moment> MomentsOf(Battle battle, int spell, Member caster, Cell at, IReadOnlyList<Member> hit)
    {
        var fallen = hit.Where(m => m.Has(MemberState.Fallen)).ToList();
        foreach (var m in fallen)
            m.Set(MemberState.Fallen, false);
        // numbers of its own, so that looking at a spell does not change the game
        var show = new SpellShow(battle, spell, caster, at, new Rng(Random.Shared.Next(1 << 16)));
        var moments = show.Play().Select(p => new Moment(p, show.AreaShown, [.. show.Gone])).ToList();
        foreach (var m in fallen)
            m.Set(MemberState.Fallen);
        return moments;
    }

    static IEnumerable<Cell> AreaOf(Battle battle, int spell, Member caster, Cell at)
    {
        int radius = Spells.Radius(battle, spell, caster);
        return Enumerable.Range(0, battle.Ground.Height).SelectMany(y => Enumerable.Range(0, battle.Ground.Width).Select(x => new Cell(x, y)))
            .Where(c => c.Distance(at) < radius);
    }

    /// <summary>The effect that goes with a spell on the map.</summary>
    public static int SoundOf(int spell) => spell switch
    {
        Spells.MagicArrow => 29, Spells.Blast => 42, Spells.Thunder => 39, Spells.Fireball => 48, Spells.Meteor => 35,
        Spells.Blizzard => 25, Spells.Tornado => 36, Spells.TurnUndead => 43, Spells.Earthquake => 38, Spells.Heal1 => 47,
        Spells.Heal2 or Spells.ForceHeal2 or Spells.Sleep or Spells.Charm => 49, Spells.ForceHeal1 => 44,
        Spells.Protection1 or Spells.Protection2 => 41, Spells.Attack1 or Spells.Attack2 => 37,
        Spells.Teleport or Spells.Again => 46, Spells.Decline => 50, _ => 32,
    };
}
