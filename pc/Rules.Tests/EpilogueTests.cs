namespace Langrisser.Rules.Tests;

public class EpilogueTests
{
    static GameTables Tables => GameData.Tables;

    [GameDataFact]
    public void EveryEndingTellsOfEverybody()
    {
        const int lines = 199;
        var told = new HashSet<int>();
        for (int ending = Epilogue.FirstEnding; ending <= Epilogue.LastEnding; ending++)
            foreach (var role in Epilogue.RolesOf(Tables, ending))
                foreach (bool flags in new[] { false, true })
                    foreach (var (kills, defeats) in new[] { (0, 0), (0, 1), (250, 0), (250, 3) })
                    {
                        var save = new SaveData();
                        var (hero, story) = (save.Hero(role.UnitId), save.Story);
                        (hero.Kills, hero.Defeats) = (kills, defeats);
                        foreach (int f in new[] { 97, 80, 62, 68, 118 })
                            story[f] = flags;
                        var found = Epilogue.Lines(Tables, save, ending, role).ToList();
                        Assert.NotEmpty(found);
                        Assert.All(found, l => Assert.InRange(l, 1, lines));
                        told.UnionWith(found);
                    }
        Assert.InRange(told.Count, 150, lines);
    }

    [GameDataFact]
    public void NobodyIsHitWhileAHeroShowsHisWayOfFighting()
    {
        foreach (var role in Epilogue.RolesOf(Tables, 80).Concat(Epilogue.RolesOf(Tables, 87)))
        {
            var save = new SaveData();
            var hero = save.Hero(role.UnitId);
            hero.Class = 1;
            var fight = Epilogue.FightOf(Tables, save, role);
            for (int i = Epilogue.StepsOf(Tables, fight); i > 0; i--)
                fight.Step();
            Assert.Equal(1, fight.Defender.Side.Hp - fight.Defender.Lost);
        }
    }
}
