using Godot;
using Langrisser.Rules;

namespace Langrisser.Game;

/// <summary>
/// The menu of an empty cell and what it opens (0x0603C624): saving, loading, the goals, the settings. As in the original
/// all windows lie in one layer, so an upper one hides what is below it.
/// </summary>
public partial class MapMenu(Theatre stage, Battle battle, TurnFlow flow, Director director, Func<SavedGame> now) : SaveQuestion(stage?.Texts!, now)
{
    public MapMenu() : this(null!, null!, null!, null!, null!) { }

    /// <summary>A game was chosen to go on from.</summary>
    public SavedGame? Loaded { get; private set; }

    /// <summary>True if the turn is to end or another game begins.</summary>
    public async Task<bool> Run()
    {
        string[] lines = ["저장", "불러오기", "승리 조건", "게임 설정", "페이즈 종료"];
        const int save = 0, load = 1, goals = 2, settings = 3, end = 4, step = 2;
        int line = 0;
        while (true)
        {
            var menu = Open(5, 4, 11, step * lines.Length + 2, s =>
            {
                for (int i = 0; i < lines.Length; i++)
                    s.Write(lines[i], s.ColumnFor(lines), 1 + step * i);
            });
            while ((line = await menu.Choose(new(menu.ColumnFor(lines) - 1, 1, lines.Length, step), line)) is save or load)
                if (line == save)
                    await Save();
                else if (await Load())
                    return true;
            menu.QueueFree();                   // the other two take the menu away and bring it back
            switch (line)
            {
                case goals: await Goals(); break;
                case settings: await ChangeSettings(); break;
                default: return line == end;
            }
        }
    }

    /// <summary>0x0603C260. The turn's beginning, which we save by ourselves, is one more line than in the original.</summary>
    async Task<bool> Load()
    {
        const int question = 0, loading = 138, row = 4, step = 2;
        int[] places = [Saves.InBattle, .. Enumerable.Range(Saves.FirstBetween, Saves.Between), Saves.Automatic];
        var games = places.Select(Saves.Read).ToList();
        var told = places.Select((p, i) => Saves.Describe(p, games[i], Texts, battle.Tables).ToList()).ToList();
        // the longest title with a turn of three figures would reach over the frame; all lines take the same letters
        const int across = 30, half = 8;
        int letters = Sheet.Large;
        while (told.Max(line => Skin.Font.GetStringSize(string.Concat(line.Select(t => t.Text)), fontSize: letters).X) > (across - 2 - Sheet.Margin) * Side)
            letters -= half;
        var box = Open(7, 6, across, row + step * places.Length + 1, s =>
        {
            s.Line(Texts.System(question), 1, left: true);
            for (int i = 0; i < places.Length; i++)
            {
                float x = 2;
                foreach (var (text, colour) in told[i])
                {
                    s.Write(text, x, row + step * i, letters, colour: colour);
                    x += Skin.Font.GetStringSize(text, fontSize: letters).X / Side;
                }
            }
        });
        int answer = 0;
        while ((answer = await box.Choose(new(1, row, places.Length, step), answer)) != Sheet.Cancelled)
        {
            if (games[answer] is not { } game || !Main.Playable(game.Save.Scenario))
                continue;
            Line(Texts.System(loading));
            await Pace.Pictures(this, 18);
            Loaded = game;
            return true;
        }
        box.QueueFree();
        return false;
    }

    /// <summary>The story flag after which a scenario has another aim (0x0603BDE8).</summary>
    static readonly Dictionary<int, int> NewAim = new() { [21] = 94, [55] = 94, [60] = 96, [89] = 108, [90] = 109 };

    /// <summary>0x0603BDE8. The lines stand at their places even if some are empty.</summary>
    async Task Goals()
    {
        var save = stage.Scene.Battle.Save;
        int first = NewAim.TryGetValue(save.Scenario, out int flag) && save.Story[flag] ? 9 : 4;
        int[] lines = [1, first, first + 1, first + 2, 2, 3, first + 3, first + 4];
        var box = Open(4, 2, 32, 18, s =>
        {
            var texts = lines.Select(l => Texts.Line("objectives", l)).ToList();
            for (int i = 0; i < lines.Length; i++)
                s.Write(texts[i], s.ColumnFor(texts) - 1, 1 + 2 * i);
        });
        await Button();
        box.QueueFree();
    }

    /// <summary>The windows of the settings: narrower than the original's 28 tiles, as the words are.</summary>
    const int Wide = 23;

    /// <summary>0x0603C50C: five settings of two values; the green sign stands before the one that holds. The last line is ours.</summary>
    async Task ChangeSettings()
    {
        const int one = 11, other = 17, upper = 0x6F, lower = 0x7F, step = 2;
        string[] speeds = ["고속", "보통"], switches = ["ON", "OFF"];
        (string Name, string[] Values, Func<Settings, bool> First, Func<Settings, Settings> Other)[] lines =
        [
            ("게임 설정", speeds, s => s.FastWalk, s => s with { FastWalk = !s.FastWalk }),
            ("표시 설정", speeds, s => s.FastText, s => s with { FastText = !s.FastText }),
            ("전투 장면", switches, s => s.FightScenes, s => s with { FightScenes = !s.FightScenes }),
            ("PCM 음성", switches, s => s.Voices, s => s with { Voices = !s.Voices }),
            ("고속 전투", switches, s => s.FastFights, s => s with { FastFights = !s.FastFights }),
        ];
        int line = 0;
        while (true)
        {
            var box = Open(6, 4, Wide, step * lines.Length + 4, s =>
            {
                for (int i = 0; i < lines.Length; i++)
                {
                    float y = 1 + step * i;
                    var (name, values, first, _) = lines[i];
                    s.Write(name, 2, y);
                    foreach (var (value, at) in new[] { (values[0], one), (values[1], other) })
                        if (values == switches)
                            s.Capitals(value, at + .2f, y);
                        else
                            s.Write(value, at + .2f, y);          // clear of the sign before it
                    int x = (first(Settings.Now) ? one : other) - 1;
                    s.Sign(upper, x, y);
                    s.Sign(lower, x, y + 1);
                }
                s.Write("편의 기능, 소리, 화질, 끝내기", 2, 1 + step * lines.Length);
            });
            while ((line = await box.Choose(new(1, 1, lines.Length + 1, step), line)) >= 0 && line < lines.Length)
            {
                Settings.Change(lines[line].Other(Settings.Now));
                flow.FightScenes = director.FightScenes = Settings.Now.FightScenes;
                box.Fresh();
            }
            box.QueueFree();
            if (line == Sheet.Cancelled)
                return;
            await ChangeOurs();
        }
    }

    /// <summary>What the original does not have: loudness, picture, the recordings of two releases (the user's wish, 2026-12-24), and leaving.</summary>
    async Task ChangeOurs()
    {
        const int value = 14, aids = 5, leave = 6, step = 2;
        string[] names = ["소리 크기", "화질", "음악", "대화 음성", "마법 외치기", "편의 기능", "게임 끝내기"];
        static string Release(bool fx) => fx ? "PC-FX판" : "새턴판";
        string[] Values()
        {
            var (s, c) = (Settings.Now, Settings.Now.Sound);
            return [s.Volume == 0 ? "끔" : $"{s.Volume}%", s.Rich ? "높음" : "보통", Release(c.FxMusic), Release(c.FxVoices), c.SpellCalls ? "PC-FX판" : "없음"];
        }
        var box = Open(6, 4, Wide, step * names.Length + 2, s =>
        {
            var values = Values();
            for (int i = 0; i < names.Length; i++)
            {
                bool pale = i is > 1 and < aids && !(i == 2 ? Sounds.HasFx : Sounds.HasFxVoices);
                s.Write(names[i], 2, 1 + step * i, pale: pale);
                if (i < values.Length)
                    s.Write(values[i], value, 1 + step * i, pale: pale, colour: Skin.Yellow);
            }
        });
        int line = 0;
        while ((line = await box.Choose(new(1, 1, names.Length, step), line)) != Sheet.Cancelled)
        {
            var (s, c) = (Settings.Now, Settings.Now.Sound);
            switch (line)
            {
                case 0: Settings.Change(s with { Volume = s.Volume == 0 ? 100 : s.Volume - 25 }); break;
                case 1: Settings.Change(s with { Rich = !s.Rich }); break;
                case 2 when Sounds.HasFx: Settings.Change(s with { Sound = c with { FxMusic = !c.FxMusic } }); break;
                case 3 when Sounds.HasFxVoices: Settings.Change(s with { Sound = c with { FxVoices = !c.FxVoices } }); break;
                case 4 when Sounds.HasFxVoices: Settings.Change(s with { Sound = c with { SpellCalls = !c.SpellCalls } }); break;
                case aids: await ChangeAids(); break;
                case leave when await Asks("게임을 끝내시겠습니까?", 24): Main.Leave(GetTree()); break;
            }
            box.Fresh();
        }
        box.QueueFree();
    }

    /// <summary>What makes the game easier to play than the original was (the user's choice, 2026-12-24).</summary>
    async Task ChangeAids()
    {
        const float value = 19, step = 1.6f, first = .8f;     // clear of the status bar
        string[] names = ["전투 결과 예측", "적 공격 범위 (T)", "탐색 마법", "전투 돌입 연출", "전투 배경 효과", "전투 타격 효과", "맵 날씨와 바람", "마법 빛 효과", "화면 끝에서 맵 이동", "진행 속도"];
        static string Switched(bool on) => on ? "켬" : "끔";
        var box = Open(6, 2, Wide, 18, s =>
        {
            var now = Settings.Now;
            string[] values = [Switched(now.Foresees), Switched(now.ShowsThreat), Switched(now.Searches), Switched(now.Dives), Switched(now.FightScenery), Switched(now.FightLights && now.FightScenery), Switched(now.MapMood), Switched(now.SpellLights), Switched(now.EdgesMove), System.FormattableString.Invariant($"{now.Speed}배")];
            for (int i = 0; i < names.Length; i++)
            {
                s.Write(names[i], 2, first + step * i);
                s.Write(values[i], value, first + step * i, colour: Skin.Yellow);
            }
        });
        int line = 0;
        while ((line = await box.Choose(new(1, first, names.Length, step), line)) != Sheet.Cancelled)
        {
            var now = Settings.Now;
            Settings.Change(line switch
            {
                0 => now with { Foresees = !now.Foresees },
                1 => now with { ShowsThreat = !now.ShowsThreat },
                2 => now with { Searches = !now.Searches },
                3 => now with { Dives = !now.Dives },
                4 => now with { FightScenery = !now.FightScenery },
                5 => now.FightLights && now.FightScenery ? now with { FightLights = false } : now with { FightLights = true, FightScenery = true },      // they need the light of the scenery
                6 => now with { MapMood = !now.MapMood },
                7 => now with { SpellLights = !now.SpellLights },
                8 => now with { EdgesMove = !now.EdgesMove },
                _ => now with { Speed = Settings.Speeds.FirstOrDefault(s => s > now.Speed, 1) },
            });
            box.Fresh();
        }
        box.QueueFree();
    }
}
