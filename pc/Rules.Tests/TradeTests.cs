namespace Langrisser.Rules.Tests;

/// <summary>The shop and what the heroes wear, against docs/program/09.md, 4.</summary>
public class TradeTests
{
    const int Knife = 1, Wand = 4, Orb = 12, SmallShield = 21, Robe = 26, Cross = 30;

    static Battle Before(int scenario) =>
        ScenarioStart.Create(GameData.Tables, ScenarioStart.NewGame(GameData.Tables), GameData.Scenario(scenario), new Rng());

    [GameDataFact]
    public void TheShopHasWhatTheOriginalHas()
    {
        Assert.Equal([Knife, SmallShield], Trade.Goods(Before(1)));
        Assert.Equal([Knife, Robe], Trade.Goods(Before(2)));
        Assert.Equal([Wand, Robe, Cross], Trade.Goods(Before(5)));
        Assert.Equal([1, 2, 3, 21, 22, 26], Trade.Goods(Before(3)));
    }

    [GameDataFact]
    public void BuyingWearingAndSelling()
    {
        var battle = Before(1);
        var (u, bag) = (battle.Units[0], battle.Save.Bag);
        int at = Combat.Values(battle, u[0], default).At;
        Assert.True(Trade.Buy(battle, Knife));
        Assert.Equal(45, battle.Save.Money);
        Assert.True(Trade.Wear(battle, u, weapon: true, Knife));
        Assert.Equal((Knife, u.Id), bag[0]);
        Assert.Equal(at + 1, Combat.Values(battle, u[0], default).At);
        Assert.False(Trade.Sell(battle, Knife));                    // still worn
        Assert.False(Trade.Wear(battle, u, weapon: false, Knife));  // not a shield
        Assert.True(Trade.Wear(battle, u, weapon: true, 0));
        Assert.Equal((0, (Knife, Bag.Nobody)), (u.Item1, bag[0]));
        Assert.True(Trade.Sell(battle, Knife));
        Assert.Equal(48, battle.Save.Money);
        Assert.Equal(-1, bag.Find(Knife));
        Assert.False(Trade.Wear(battle, u, weapon: true, Knife));
    }

    [GameDataFact]
    public void ChangingGivesTheOldThingBackAndTheOrbDoublesMagic()
    {
        var battle = Before(1);
        var (u, bag) = (battle.Units.First(u => u.Id > 0 && Trade.CanWear(battle, u, Knife)), battle.Save.Bag);
        (bag[0], bag[1], bag[2]) = ((Knife, Bag.Nobody), (2, Bag.Nobody), (Orb, Bag.Nobody));
        Assert.True(Trade.Wear(battle, u, true, Knife));
        Assert.True(Trade.Wear(battle, u, true, 2));
        Assert.Equal(((Knife, Bag.Nobody), (2, u.Id)), (bag[0], bag[1]));
        Assert.False(Trade.Wear(battle, battle.Units[0], true, Orb));       // for priests and mages only

        u[0].Class = Enumerable.Range(1, 100).First(c => battle.Tables.TroopType(c) == 12);
        battle.Save.Hero(u.Id).MaxMp = 7;
        Assert.True(Trade.Wear(battle, u, true, Orb));
        Assert.Equal((14, 14), (u.Mp, u.MaxMp));
        Assert.True(Trade.Wear(battle, u, true, 0));
        Assert.Equal((7, 7), (u.Mp, u.MaxMp));
    }
}
