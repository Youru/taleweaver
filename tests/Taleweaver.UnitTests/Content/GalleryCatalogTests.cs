using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Gallery;

namespace Taleweaver.UnitTests.Content;

/// <summary>The gallery: named and kept secret by the catalogue, else by the folder.</summary>
public class GalleryCatalogTests
{
    private static Dictionary<string, string> Name(string name) => new() { ["en"] = name };

    private static readonly Catalog Catalog = new(
    [
        new Pack
        {
            Manifest = new PackManifest
            {
                Id = "hb",
                Name = Name("Homebrew"),
                HiddenCards = new Dictionary<string, IReadOnlyList<string>> { ["large:H1"] = ["hb:combatant/wolf-queen"], ["small:H1"] = ["hb:initiative/wolf-queen"], ["large:H2"] = ["hb:item/relic"] },
                Portraits = new Dictionary<string, string> { ["wolf"] = "assets/hb/portraits/wolf.png", ["wolf-queen"] = "assets/hb/portraits/wolf-queen.png" },
            },
            Combatants =
            [
                new Combatant { Id = "hb:combatant/wolf", Family = "wolf", Name = Name("Wolf"), Kind = "intelligent", LootLevel = "rare", Image = "assets/hb/cards/wolf.jpg", ImageBack = "assets/hb/cards/wolf_back.jpg" },
                new Combatant { Id = "hb:combatant/wolf-queen", Family = "wolf-queen", Name = Name("Wolf Queen"), Kind = "intelligent", Image = "assets/hb/cards/wolf-queen.jpg" },
            ],
            InitiativeCards = [new InitiativeCard { Id = "hb:initiative/wolf-queen", Label = "Wolf Queen", Family = "wolf-queen", Hidden = true, Image = "assets/hb/initiative/wolf-queen.jpg" }],
            Items =
            [
                new Item { Id = "hb:item/sword", Name = Name("Sword"), Type = "weapon", Image = "assets/hb/items/sword.jpg" },
                new Item { Id = "hb:item/relic", Name = Name("Relic"), Type = "core", Story = true, Image = "assets/hb/items/relic.jpg" },
            ],
        },
    ]);

    private static GalleryPicture Find(string image, params string[] files) =>
        GalleryCatalog.Build(Catalog, files.Length > 0 ? files : [image]).Single(p => p.Image == image);

    [Fact]
    public void ACard_ComesOnce_WithItsBack()
    {
        var pictures = GalleryCatalog.Build(Catalog, ["assets/hb/cards/wolf.jpg", "assets/hb/cards/wolf_back.jpg"]);

        pictures.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Back = "assets/hb/cards/wolf_back.jpg", Category = GalleryCategory.Enemies, Detail = "rare", Pack = "hb", Hidden = false });
    }

    [Theory]
    [InlineData("assets/hb/cards/wolf-queen.jpg", true)]
    [InlineData("assets/hb/items/relic.jpg", true)]
    [InlineData("assets/hb/items/sword.jpg", false)]
    [InlineData("assets/hb/portraits/wolf.png", false)]
    [InlineData("assets/hb/portraits/wolf-queen.png", true)]
    [InlineData("assets/hb/items/nobody-knows.jpg", true)]
    [InlineData("assets/hb/tiles/hidden/vault.png", true)]
    [InlineData("assets/hb/tiles/vault.png", false)]
    public void WhatIsSecret_OrUnknown_IsHidden(string image, bool hidden) => Find(image).Hidden.Should().Be(hidden);

    [Theory]
    [InlineData("assets/hb/tokens/seal.png")]
    [InlineData("assets/hb/standees/wolf.png")]
    [InlineData("assets/hb/dice/red.png")]
    [InlineData("assets/hb/loot-cards/rare.jpg")]
    [InlineData("assets/hb/small-cards/unknown.jpg")]
    [InlineData("assets/rulebook/art/cover.jpg")]
    [InlineData("assets/templates/items/frame.png")]
    public void WhatIsNeitherCardTileNorPortrait_IsLeftOut(string image) => GalleryCatalog.Build(Catalog, [image]).Should().BeEmpty();

    [Fact]
    public void APackagedPicture_KeepsTheCataloguesName()
    {
        // The packaged app holds WebP files: the catalogue still says .jpg
        Find("assets/hb/items/sword.jpg", "assets/hb/items/sword.webp").Name["en"].Should().Be("Sword");
        GalleryCatalog.Build(Catalog, ["assets/hb/items/sword.webp"]).Should().ContainSingle();
    }

    [Fact]
    public void ACardOfTheCatalogue_WithoutItsFile_IsLeftOut() => GalleryCatalog.Build(Catalog, []).Should().BeEmpty();

    [Fact]
    public void ABossRevealedInAnEarlierFight_IsNoLongerInPlay_ARevealedItemIs()
    {
        var state = new GameState { Scenario = "hb:scenario/hunt", Campaign = new CampaignState { RevealedHiddenCards = ["large:H1", "small:H1", "large:H2"] } };

        GamePictures.Of(state, null, null, Catalog).Keys.Should().Equal("assets/hb/items/relic.jpg");
    }
}
