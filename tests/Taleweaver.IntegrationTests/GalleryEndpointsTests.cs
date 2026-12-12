using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Features.Gallery;
using Taleweaver.Api.Features.Games;
using Taleweaver.Api.Features.Rooms;

namespace Taleweaver.IntegrationTests;

/// <summary>The gallery, the pictures of a game, and those left on the players' screens.</summary>
public class GalleryEndpointsTests(RepositoryFactory factory) : IClassFixture<RepositoryFactory>
{
    private readonly HttpClient _gm = factory.CreateClient();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [ContentFact]
    public async Task TheGallery_HidesTheHiddenCards_AndEveryPictureOpens()
    {
        var gallery = (await _gm.GetFromJsonAsync<List<GalleryPicture>>("/api/gallery", JsonDefaults.Options, Token))!;

        gallery.Select(p => p.Image).Should().OnlyHaveUniqueItems();
        gallery.Where(p => p.Image.Contains("/hidden/", StringComparison.Ordinal)).Should().NotBeEmpty().And.OnlyContain(p => p.Hidden);
        gallery.Should().OnlyContain(p => GalleryCategory.All.Contains(p.Category));
        foreach (var sample in gallery.GroupBy(p => p.Category).Select(g => g.First()))
        {
            (await _gm.GetAsync("/api/" + sample.Image, Token)).StatusCode.Should().Be(HttpStatusCode.OK, sample.Category);
        }
    }

    [ContentFact]
    public async Task APhone_ReadsNeitherTheGallery_NorTheGamesPictures()
    {
        var (game, _) = await OpenGame();
        using var phone = Phone();

        (await phone.GetAsync("/api/gallery", Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await phone.GetAsync($"/api/games/{game.Id}/pictures", Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await phone.PutAsJsonAsync($"/api/games/{game.Id}/room/display", new RoomEndpoints.DisplayRequest([]), JsonDefaults.Options, Token))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [ContentFact]
    public async Task AGamesPictures_AreItsPartys()
    {
        var (game, _) = await OpenGame();

        var pictures = (await _gm.GetFromJsonAsync<List<GalleryPicture>>($"/api/games/{game.Id}/pictures", JsonDefaults.Options, Token))!;

        pictures.Where(p => p.Category == GalleryCategory.Adventurers).Should().HaveCount(game.State.Campaign.Party.Count);
    }

    [ContentFact]
    public async Task PicturesLeftOnShow_ReachPhonesAndTables_UntilRemoved()
    {
        var (game, room) = await OpenGame();
        using var phone = Phone();
        var joined = (await (await phone.PostAsJsonAsync($"/api/rooms/{room.Code}/seats", new RoomEndpoints.JoinRequest("Léa", null), JsonDefaults.Options, Token))
            .Content.ReadFromJsonAsync<RoomEndpoints.JoinResponse>(JsonDefaults.Options, Token))!;
        phone.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Seat", joined.SeatToken);
        using var table = Phone();
        var pairing = (await (await _gm.PostAsync($"/api/games/{game.Id}/room/screens/table", null, Token)).Content.ReadFromJsonAsync<ScreenEndpoints.PairingResponse>(JsonDefaults.Options, Token))!;
        var claimed = (await (await table.PostAsJsonAsync("/api/screens/claim", new ScreenEndpoints.ClaimRequest(pairing.Token), JsonDefaults.Options, Token))
            .Content.ReadFromJsonAsync<ScreenEndpoints.ClaimResponse>(JsonDefaults.Options, Token))!;
        table.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Table", claimed.Token);
        var card = (await _gm.GetFromJsonAsync<List<GalleryPicture>>("/api/gallery", JsonDefaults.Options, Token))!.First(p => p.Category == GalleryCategory.Enemies && !p.Hidden).Image;
        (await phone.GetAsync("/api/" + card, Token)).StatusCode.Should().Be(HttpStatusCode.NotFound, "nobody showed it");

        await Display(game.Id, new DisplayedPicture(card, "Gardien", 90));

        (await View<PlayerView>(phone, $"/api/rooms/{room.Code}/me")).Display.Should().Equal(new DisplayedPicture(card, "Gardien", 90));
        (await View<TableScreenView>(table, "/api/screens/table")).Display.Should().ContainSingle();
        (await phone.GetAsync("/api/" + card, Token)).StatusCode.Should().Be(HttpStatusCode.OK);

        await Display(game.Id);

        (await View<TableScreenView>(table, "/api/screens/table")).Display.Should().BeEmpty();
        (await phone.GetAsync("/api/" + card, Token)).StatusCode.Should().Be(HttpStatusCode.NotFound, "removed");
    }

    [ContentFact]
    public async Task TheDisplay_TakesOnlyPicturesOfTheGame_AndNotTooMany()
    {
        var (game, _) = await OpenGame();

        (await Put(game.Id, new DisplayedPicture("../secret.json"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Put(game.Id, [.. Enumerable.Range(0, RoomService.MaxDisplayed + 1).Select(i => new DisplayedPicture($"assets/{i}.png"))]))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private Task<HttpResponseMessage> Put(string game, params DisplayedPicture[] pictures) =>
        _gm.PutAsJsonAsync($"/api/games/{game}/room/display", new RoomEndpoints.DisplayRequest(pictures), JsonDefaults.Options, Token);

    private async Task Display(string game, params DisplayedPicture[] pictures) => (await Put(game, pictures)).EnsureSuccessStatusCode();

    private static async Task<T> View<T>(HttpClient client, string path) => (await client.GetFromJsonAsync<T>(path, JsonDefaults.Options, Token))!;

    private HttpClient Phone()
    {
        var phone = factory.CreateClient();
        phone.DefaultRequestHeaders.Add("X-Forwarded-For", "192.168.1.31");
        return phone;
    }

    private async Task<(GameView Game, RoomView Room)> OpenGame()
    {
        var started = await _gm.PostAsJsonAsync("/api/games", new StartGame.Request("um1:scenario/act1", ["Rook", "Nightingale"]), JsonDefaults.Options, Token);
        var game = (await started.Content.ReadFromJsonAsync<GameView>(JsonDefaults.Options, Token))!;
        var room = await _gm.PostAsync($"/api/games/{game.Id}/room", null, Token);
        return (game, (await room.Content.ReadFromJsonAsync<RoomView>(JsonDefaults.Options, Token))!);
    }
}
