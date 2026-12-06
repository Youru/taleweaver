using AwesomeAssertions;
using Taleweaver.Api.Content;

namespace Taleweaver.UnitTests.Content;

public sealed class TileTests
{
    private static readonly Tile Sheet = new()
    {
        Id = "x:tile/sheet",
        Name = "Sheet",
        Size = new TileSize(8, 11),
        Terrain = ["w......."],
    };

    [Fact]
    public void A_quarter_turn_swaps_the_footprint_of_a_sheet()
    {
        Tile.Footprint(new MapTile(Sheet.Id, 2, 3, 90), Sheet).Should().Be(new Rect(2, 3, 11, 8));
        Tile.Footprint(new MapTile("missing", 0, 0, 90), null).Should().Be(new Rect(0, 0, 6, 6));
    }

    [Fact]
    public void Printed_terrain_turns_within_the_footprint()
    {
        var laid = new MapTile(Sheet.Id, 0, 0, 90);

        Sheet.PrintedTerrain(laid).Should().ContainSingle().Which.Cell.Should().Be(new Cell(10, 0));
        Tile.Covers(laid, Sheet, new Cell(10, 7)).Should().BeTrue();
        Tile.Covers(laid, Sheet, new Cell(7, 10)).Should().BeFalse();
    }
}
