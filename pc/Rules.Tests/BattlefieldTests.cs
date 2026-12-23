using Langrisser.Rules;

namespace Langrisser.Rules.Tests;

public class BattlefieldTests
{
    // terrain 0 costs 1, terrain 1 costs 2 for walkers (type 0), terrain 2 is a wall except for fliers (type 1)
    static readonly RuleTables Rules = new([[1, 2, -1], [1, 1, 1]], [[5, 10, 0], [25, 25, 25]], ["평지", "숲", "벽"]);

    static Unit Unit(int side, int x, int y, int move = 3, int type = 0, int troops = 0)
    {
        var u = new Unit { Side = side };
        for (int i = 0; i <= troops; i++)
            u.Members.Add(new Member { X = i == 0 ? x : -1, Y = i == 0 ? y : -1, Move = move, TroopType = type, Hp = 10, Unit = u });
        return u;
    }

    static Battlefield Field(string[] map, params Unit[] units) => new(new Scenario
    {
        Width = map[0].Length, Height = map.Length,
        Terrain = map.SelectMany(r => r).Select(c => c - '0').ToArray(), Units = [.. units],
    }, Rules);

    [Fact]
    public void Costs_add_up_to_at_most_the_movement()
    {
        var u = Unit(1, 0, 0);
        var range = Field(["00100"], u).Reach(u.Members[0]);
        Assert.Equal([0, 1, 2], range.Stops.Select(c => c.X).Order());   // 1 + 2 uses all 3 points
        Assert.Equal(0, range.Left[new Cell(2, 0)]);
    }

    [Fact]
    public void Walls_stop_walkers_but_not_fliers()
    {
        var walker = Unit(1, 0, 0);
        var flier = Unit(1, 0, 0, type: 1);
        Assert.DoesNotContain(new Cell(2, 0), Field(["020"], walker).Reach(walker.Members[0]).Stops);
        Assert.Contains(new Cell(2, 0), Field(["020"], flier).Reach(flier.Members[0]).Stops);
    }

    [Fact]
    public void Enemies_block_and_allies_can_be_passed()
    {
        var u = Unit(1, 0, 0);
        Assert.Single(Field(["0000"], u, Unit(4, 1, 0)).Reach(u.Members[0]).Stops);
        var past = Field(["0000"], u, Unit(3, 1, 0)).Reach(u.Members[0]).Stops;
        Assert.Contains(new Cell(2, 0), past);
        Assert.DoesNotContain(new Cell(1, 0), past);
    }

    [Fact]
    public void The_path_takes_the_cheapest_way()
    {
        var u = Unit(1, 0, 0, move: 6);
        var f = Field(["01110", "00000"], u);   // 7 points straight on, 6 around the wood
        var path = f.Move(u.Members[0], new Cell(4, 0));
        Assert.Equal([new(0, 0), new(0, 1), new(1, 1), new(2, 1), new(3, 1), new(4, 1), new(4, 0)], path);
        Assert.Equal(Facing.Up, u.Members[0].Facing);
    }

    [Fact]
    public void A_member_moves_once_per_turn_and_a_move_can_be_undone()
    {
        var u = Unit(1, 0, 0);
        var m = u.Members[0];
        var f = Field(["00000"], u);
        Assert.NotEmpty(f.Move(m, new Cell(2, 0)));
        Assert.Empty(f.Move(m, new Cell(3, 0)));
        Assert.Same(m, f.Undo());
        Assert.Equal(new Cell(0, 0), m.Cell);
        Assert.NotEmpty(f.Move(m, new Cell(1, 0)));
        f.EndTurn();
        Assert.Null(f.Undo());
        Assert.NotEmpty(f.Move(m, new Cell(3, 0)));
        Assert.Same(m, f.MemberAt(new Cell(3, 0)));
        Assert.Null(f.MemberAt(new Cell(1, 0)));
    }

    [Fact]
    public void Only_the_player_can_be_moved()
    {
        var enemy = Unit(4, 0, 0);
        Assert.Empty(Field(["000"], enemy).Move(enemy.Members[0], new Cell(1, 0)));
    }

    [Fact]
    public void Troops_start_on_free_cells_next_to_their_commander()
    {
        var u = Unit(1, 1, 1, troops: 4);
        Field(["000", "000", "000"], u);
        Assert.Equal(5, u.Members.Select(m => m.Cell).Distinct().Count());
        Assert.All(u.Members.Skip(1), m => Assert.Equal(1, Math.Abs(m.X - 1) + Math.Abs(m.Y - 1)));
    }
}
