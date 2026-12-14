using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Games;
using Taleweaver.Api.Features.Packs;
using Taleweaver.Api.Features.Rooms;
using Taleweaver.Api.Storage;

namespace Taleweaver.IntegrationTests;

/// <summary>On the real content, a phone reads no secret card until the game reveals it (room-spec §8).</summary>
public class PhoneSecretsTests(RepositoryFactory factory) : IClassFixture<RepositoryFactory>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [ContentFact]
    public async Task APhone_ReadsTheSecretCardsOnlyOnceRevealed()
    {
        var gm = factory.CreateClient();
        var started = await gm.PostAsJsonAsync("/api/games", new StartGame.Request("um1:scenario/act1", []), JsonDefaults.Options, Token);
        var game = (await started.Content.ReadFromJsonAsync<GameView>(JsonDefaults.Options, Token))!;
        (await gm.PostAsync($"/api/games/{game.Id}/room", null, Token)).EnsureSuccessStatusCode();
        using var phone = factory.CreateClient();
        phone.DefaultRequestHeaders.Add("X-Forwarded-For", "192.168.1.30");
        var catalog = await factory.Services.GetRequiredService<CatalogProvider>().GetAsync(Token);
        var packs = catalog.Packs;

        (await Read<Item>(phone, "items")).Should().NotBeEmpty().And.NotContain(i => i.Story || i.Tier == "monster");
        // Familiars and Exalted Espers are cards of the box (rulebook p. 76), not of the story
        (await Read<Discipline>(phone, "disciplines")).Should().NotBeEmpty()
            .And.NotContain(d => d.Story && d.Tree != Discipline.FamiliarTree && d.Tree != Discipline.ExaltedTree);
        (await Read<InitiativeCard>(phone, "initiative")).Should().NotBeEmpty().And.OnlyContain(c => c.Adventurer);
        var board = await phone.GetFromJsonAsync<GetBoardPieces.Response>("/api/catalog/board", JsonDefaults.Options, Token);
        board!.Families.Should().BeEmpty();
        // An adventurer's own standee is public, even where a combatant of that name borrows it
        var starters = packs.SelectMany(p => p.Adventurers).Where(a => !a.Hidden).SelectMany(a => a.Name.Values).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var standees = packs.SelectMany(p => p.Manifest.Figures).Where(f => starters.Contains(f.Key)).Select(f => f.Value.Image).ToHashSet();
        board.Figures.Values.Select(f => f.Image).OfType<string>().Except(standees.OfType<string>()).Should().NotIntersectWith(packs.SelectMany(p => p.Combatants).Select(c => c.Miniature).OfType<string>());

        var secrets = packs.SelectMany(p => p.Combatants).SelectMany(c => new[] { c.Image, c.ImageBack, c.Miniature })
            .Concat(packs.SelectMany(p => p.Items).Where(i => i.Story).Select(i => i.Image))
            .OfType<string>().Distinct().Except(standees.OfType<string>()).ToList();
        foreach (var picture in secrets)
        {
            (await phone.GetAsync(Url(picture), Token)).StatusCode.Should().Be(HttpStatusCode.NotFound, picture);
        }

        var tile = packs.SelectMany(p => p.Tiles).First(t => t.Image is not null).Image!;
        (await phone.GetAsync(Url(tile), Token)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Two codes are revealed: a board and an item
        string[] keys = ["large:BP1", "medium:BP3"];
        var store = factory.Services.GetRequiredService<IGameStore>();
        var saved = (await store.GetAsync(game.Id, Token))!;
        saved.State.Campaign.RevealedHiddenCards.AddRange(keys);
        await store.SaveAsync(saved, Token);
        factory.Services.GetRequiredService<Taleweaver.Api.Features.Rooms.PhoneCards>().Changed();

        var item = packs.SelectMany(p => p.Items).Single(i => i.Id == catalog.HiddenCardValues(keys[1]).Single());
        (await Read<Item>(phone, "items")).Should().ContainSingle(i => i.Id == item.Id);
        foreach (var revealed in keys.SelectMany(catalog.HiddenCard))
        {
            (await phone.GetAsync(Url(revealed.Image), Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await Read<Item>(gm, "items")).Should().Contain(i => i.Story, "the GM reads everything");
    }

    /// <summary>A game resumed midway (midway-start-spec §3.6): the player copies their own sheet, and learns no secret by it.</summary>
    [ContentFact]
    public async Task Midway_APlayerCopiesTheirOwnSheet_ButNoSecretCard()
    {
        var gm = factory.CreateClient();
        var started = await gm.PostAsJsonAsync("/api/games", new { scenario = "um1:scenario/act1", party = Array.Empty<string>(), options = new { midway = true } }, Token);
        var game = (await started.Content.ReadFromJsonAsync<GameView>(JsonDefaults.Options, Token))!;
        var room = (await (await gm.PostAsync($"/api/games/{game.Id}/room", null, Token)).Content.ReadFromJsonAsync<RoomView>(JsonDefaults.Options, Token))!;
        var catalog = await factory.Services.GetRequiredService<CatalogProvider>().GetAsync(Token);
        var offers = game.State.Preparation!.Adventurers;
        var (mine, other) = (offers.First(a => !a.Hidden).Name, offers.Last(a => !a.Hidden).Name);
        var items = catalog.Packs.SelectMany(p => p.Items).ToList();
        var dagger = items.First(i => !i.Story && i.Tier == "mundane" && !catalog.Packs.SelectMany(p => p.Manifest.HiddenCards.Values).SelectMany(v => v).Contains(i.Id)).Id;
        var secret = items.First(i => i.Story).Id;
        var secretDiscipline = catalog.Packs.SelectMany(p => p.Disciplines).First(d => d.Story && d.Tree is not (Discipline.FamiliarTree or Discipline.ExaltedTree)).Id;
        using var phone = factory.CreateClient();
        phone.DefaultRequestHeaders.Add("X-Forwarded-For", "192.168.1.31");
        var seat = (await (await phone.PostAsJsonAsync($"/api/rooms/{room.Code}/seats", new RoomEndpoints.JoinRequest("Ana", null), JsonDefaults.Options, Token))
            .Content.ReadFromJsonAsync<RoomEndpoints.JoinResponse>(JsonDefaults.Options, Token))!;
        phone.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Seat", seat.SeatToken);
        Task<HttpResponseMessage> Ask(PlayerCommand command) => phone.PostAsJsonAsync($"/api/rooms/{room.Code}/me/requests", command, JsonDefaults.Options, Token);
        Task<HttpResponseMessage> Write(AdventurerSheet sheet) => Ask(new PlayerCommand(PlayerCommand.AdventurerSheet, Sheet: sheet));

        (await Write(new AdventurerSheet { Adventurer = mine, Xp = 3 })).StatusCode.Should().Be(HttpStatusCode.Forbidden, "nobody's yet");
        (await Ask(new PlayerCommand(PlayerCommand.ChooseAdventurer, Adventurer: offers.First(a => a.Hidden).Name))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Ask(new PlayerCommand(PlayerCommand.ChooseAdventurer, Adventurer: mine))).StatusCode.Should().Be(HttpStatusCode.OK);

        var written = await Write(new AdventurerSheet { Adventurer = mine, Xp = 3, Pack = [dagger], Injured = true });
        var view = (await written.Content.ReadFromJsonAsync<PlayerView>(JsonDefaults.Options, Token))!;
        view.Adventurers.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Name = mine, Xp = 3, Injured = true });
        view.Adventurers[0].Pack.Select(i => i.Item).Should().Equal(dagger);
        view.Preparation!.EntryNode.Should().BeNull();
        view.Preparation.Adventurers.Should().NotContain(a => a.Hidden);

        foreach (var refused in new[]
                 {
                     new AdventurerSheet { Adventurer = mine, Equipped = [secret] },
                     new AdventurerSheet { Adventurer = mine, Pack = ["um1:item/nothing"] },
                     new AdventurerSheet { Adventurer = mine, Disciplines = [secretDiscipline] },
                 })
        {
            var answer = await Write(refused);
            answer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await answer.Content.ReadAsStringAsync(Token)).Should().Contain("Rooms.AskTheGm");
        }

        (await Write(new AdventurerSheet { Adventurer = other, Xp = 9 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // The GM adds the secret card: the player keeps it when correcting the rest
        (await gm.PutAsJsonAsync($"/api/games/{game.Id}/preparation/adventurer-sheet", new AdventurerSheet { Adventurer = mine, Equipped = [secret] }, JsonDefaults.Options, Token)).EnsureSuccessStatusCode();
        (await Write(new AdventurerSheet { Adventurer = mine, Equipped = [secret, dagger] })).StatusCode.Should().Be(HttpStatusCode.OK);

        // Let go, a sheet already copied stays in the party for whoever takes it
        (await Ask(new PlayerCommand(PlayerCommand.ReleaseAdventurer, Adventurer: mine))).StatusCode.Should().Be(HttpStatusCode.OK);
        var after = (await gm.GetFromJsonAsync<GameView>($"/api/games/{game.Id}", JsonDefaults.Options, Token))!;
        after.State.Campaign.Party.Should().ContainSingle().Which.Xp.Should().Be(3);

        // The departure takes the sheet as the phone copied it, and closes it to the phone
        (await Ask(new PlayerCommand(PlayerCommand.ChooseAdventurer, Adventurer: mine))).StatusCode.Should().Be(HttpStatusCode.OK);
        var entry = (await factory.Services.GetRequiredService<IContentStore>().GetScenarioAsync("um1:scenario/act1", Token))!.Nodes.First(n => n.Type == "storyRound").Id;
        (await gm.PutAsJsonAsync($"/api/games/{game.Id}/preparation/entry", new { node = entry }, Token)).EnsureSuccessStatusCode();
        var left = await gm.PostAsync($"/api/games/{game.Id}/preparation/departure", null, Token);
        left.StatusCode.Should().Be(HttpStatusCode.OK, await left.Content.ReadAsStringAsync(Token));
        var begun = (await left.Content.ReadFromJsonAsync<GameView>(JsonDefaults.Options, Token))!.State;
        begun.Preparation.Should().BeNull();
        begun.Campaign.Party.Should().ContainSingle().Which.Equipped.Select(i => i.Item).Should().Equal(secret, dagger);
        (await Write(new AdventurerSheet { Adventurer = mine, Xp = 50 })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // The phones of every open room read the same cards: the other tests must not see this one's
        (await gm.DeleteAsync($"/api/games/{game.Id}/room", Token)).EnsureSuccessStatusCode();
    }

    private static string Url(string picture) => "/api/" + picture;

    private static async Task<List<T>> Read<T>(HttpClient client, string table) =>
        (await client.GetFromJsonAsync<List<T>>($"/api/catalog/{table}", JsonDefaults.Options, Token))!;
}
