using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Companies;
using Taleweaver.Api.Features.Games;

namespace Taleweaver.IntegrationTests;

/// <summary>The API on taleweaver/demo (invented content), with a saves folder that may outlive one factory.</summary>
public sealed class DemoFactory(string saves) : WebApplicationFactory<Program>
{
    private readonly string _homebrew = Directory.CreateTempSubdirectory("taleweaver-homebrew-").FullName;

    public static string DemoRoot
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                var demo = Path.Combine(dir.FullName, "demo");
                if (File.Exists(Path.Combine(demo, "packs", "demo", "pack.json")))
                {
                    return demo;
                }
            }

            throw new InvalidOperationException("taleweaver/demo not found.");
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Content:RootPath", DemoRoot);
        builder.UseSetting("Content:EnabledPacks:0", "demo");
        builder.UseSetting("Content:SavesPath", saves);
        builder.UseSetting("Content:HomebrewDirectory", _homebrew);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (Directory.Exists(_homebrew))
        {
            Directory.Delete(_homebrew, recursive: true);
        }
    }
}

/// <summary>crawl-spec §5.1, K3 "Fini quand": a company plays a Rank 1 contract, comes back, plays a Rank 2 one after a restart.</summary>
public sealed class CompaniesEndpointsTests : IDisposable
{
    private const string Forest = "demo:scenario/forest-contract";
    private const string Quarry = "demo:scenario/quarry-contract";
    private const string Mill = "demo:scenario/mill-bounty";

    private readonly string _saves = Directory.CreateTempSubdirectory("taleweaver-saves-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_saves, recursive: true);

    [Fact]
    public async Task AnOrderedCompany_WinsRank1_ComesBackAfterARestart_AndAGameOverAtRank2_RestoresIt()
    {
        string id;
        using (var first = new DemoFactory(_saves))
        {
            var client = first.CreateClient();
            var created = await client.PostAsJsonAsync("/api/companies", new { name = "The Lanterns" }, Token);
            created.StatusCode.Should().Be(HttpStatusCode.Created);
            var company = await ReadAsync<CompanyView>(created);
            id = company.Company.Id;
            company.Company.Rule.Should().Be(CompanyRules.Ordered);
            company.Board.Select(c => c.Scenario).Should().Equal(Forest);
            company.MaxRank.Should().Be(2);

            (await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Quarry }, Token))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest, "Rank 2 is not on the board of an ordered company at Rank 1");

            var launched = await ReadAsync<CompaniesEndpoints.LaunchResponse>(await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Forest }, Token));
            var game = launched.Game.Id;
            launched.Game.State.Preparation.Should().NotBeNull("the first contract prepares the party within its rules");
            launched.Game.State.Preparation!.Items.Should().Contain(o => o.Unique);
            (await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Forest }, Token))
                .StatusCode.Should().Be(HttpStatusCode.Conflict, "a contract is in progress");

            await OkAsync(client.PutAsJsonAsync($"/api/games/{game}/preparation/adventurers", new { adventurer = "Mira", items = new[] { "demo:item/club" } }, Token));
            await OkAsync(client.PutAsJsonAsync($"/api/games/{game}/preparation/adventurers", new { adventurer = "Tobin" }, Token));
            var view = await OkAsync(client.PostAsync($"/api/games/{game}/preparation/departure", null, Token));
            view = await SettleAsync(client, view);
            view = await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/encounter/end-conditions/chest", null, Token)));
            view.State.Campaign.CurrentNode.Should().Be("outpost");
            view = await AnswerAsync(client, game, "explore");
            view = await SettleAsync(client, await AnswerAsync(client, game, "venture:0"));
            view = await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/encounter/end-conditions/chest", null, Token)));
            view.State.Ending.Should().Be("@victory");

            company = await client.GetFromJsonAsync<CompanyView>($"/api/companies/{id}", JsonDefaults.Options, Token);
            company!.Company.CurrentGame.Should().BeNull();
            company.Company.Rank.Should().Be(2, "the next Rank after a success");
            company.Company.Party!.Gold.Should().Be(90, "60 to start, 20 for the club, 50 at the conclusion");
            company.Company.Party.Party.Select(a => a.Name).Should().Equal("Mira", "Tobin");
            company.Company.Party.Party.Should().OnlyContain(a => a.Xp == 5, "3 to start, 2 for the chest");
            company.Company.Chronicle.Should().ContainSingle().Which.Should().Match<ChronicleEntry>(e =>
                e.Outcome == ChronicleOutcomes.Success && e.Rank == 1 && e.GoldGained == 30 && e.Encounters.Count == 2);
            company.Board.Select(c => c.Scenario).Should().BeEquivalentTo([Quarry, Mill], "a Bounty of difficulty 2 is a Rank 2 contract");
        }

        // Saved and taken up again: another server on the same saves
        using var second = new DemoFactory(_saves);
        var again = second.CreateClient();
        var list = await again.GetFromJsonAsync<List<CompanySummary>>("/api/companies", JsonDefaults.Options, Token);
        list.Should().ContainSingle().Which.Should().Match<CompanySummary>(c => c.Id == id && c.Gold == 90 && c.Successes == 1);

        (await again.PostAsync($"/api/companies/{id}/board/redraw", null, Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.PostAsync($"/api/companies/{id}/board/redraw", null, Token)).StatusCode.Should().Be(HttpStatusCode.Conflict, "once per visit");

        var rank2 = await ReadAsync<CompaniesEndpoints.LaunchResponse>(await again.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Quarry }, Token));
        var quarry = rank2.Game.Id;
        rank2.Game.State.Preparation.Should().BeNull("the party is brought in");
        rank2.Game.State.Campaign.Gold.Should().Be(90);
        rank2.Game.State.Campaign.CurrentNode.Should().Be(CompanyContract.ShopNode);
        await AnswerAsync(again, quarry, "explore");
        var played = await SettleAsync(again, await AnswerAsync(again, quarry, "venture:0"));
        played.State.Campaign.CurrentNode.Should().Be("quarry");
        played = await SettleAsync(again, await OkAsync(again.PostAsync($"/api/games/{quarry}/encounter/end-conditions/lose", null, Token)));
        played.State.Ending.Should().Be("@defeat");

        var after = await again.GetFromJsonAsync<CompanyView>($"/api/companies/{id}", JsonDefaults.Options, Token);
        after!.Company.Party!.Gold.Should().Be(90, "a Game Over brings the company back to how it entered");
        after.Company.Party.Party.Should().OnlyContain(a => a.Xp == 5);
        after.Company.Rank.Should().Be(2);
        after.Company.Status.Should().Be(CompanyStatuses.Active);
        after.Company.Chronicle.Select(e => e.Outcome).Should().Equal(ChronicleOutcomes.Success, ChronicleOutcomes.GameOver);
        after.CanRedraw.Should().BeTrue("a new visit to the office");
    }

    [Fact]
    public async Task AnEpicCompany_StartsAtRank1_AndEndsWithItsFirstDefeat()
    {
        using var factory = new DemoFactory(_saves);
        var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/companies", new { name = "Epic", rule = "epic", startRank = 2 }, Token))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var company = await ReadAsync<CompanyView>(await client.PostAsJsonAsync("/api/companies", new { name = "Epic", rule = "epic" }, Token));
        var id = company.Company.Id;
        (await client.PatchAsJsonAsync($"/api/companies/{id}", new { rank = 2 }, Token)).StatusCode.Should().Be(HttpStatusCode.Conflict, "only a Free company chooses its Rank");

        var game = (await ReadAsync<CompaniesEndpoints.LaunchResponse>(await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Forest }, Token))).Game.Id;
        await OkAsync(client.PutAsJsonAsync($"/api/games/{game}/preparation/adventurers", new { adventurer = "Mira" }, Token));
        await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/preparation/departure", null, Token)));
        await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/encounter/end-conditions/lose", null, Token)));

        var after = await client.GetFromJsonAsync<CompanyView>($"/api/companies/{id}", JsonDefaults.Options, Token);
        after!.Company.Status.Should().Be(CompanyStatuses.Finished, "a defeat ends an Epic run");
        after.Company.Party.Should().BeNull();
        (await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Forest }, Token)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task AFreeCompany_ChoosesItsRank_AndIsExportedThenImported()
    {
        using var factory = new DemoFactory(_saves);
        var client = factory.CreateClient();
        var company = await ReadAsync<CompanyView>(await client.PostAsJsonAsync("/api/companies", new { name = "Free", rule = "free", startRank = 2 }, Token));
        company.Board.Select(c => c.Scenario).Should().BeEquivalentTo([Quarry, Mill]);
        var id = company.Company.Id;

        var changed = await client.PatchAsJsonAsync($"/api/companies/{id}", new { rank = 1, name = "Freer" }, Token);
        var view = await ReadAsync<CompanyView>(changed);
        view.Company.Name.Should().Be("Freer");
        view.Board.Select(c => c.Scenario).Should().Equal(Forest);

        var file = await client.GetByteArrayAsync($"/api/companies/{id}/export", Token);
        var imported = await client.PostAsync("/api/companies/import", new ByteArrayContent(file) { Headers = { ContentType = new("application/json") } }, Token);
        imported.StatusCode.Should().Be(HttpStatusCode.Created);
        var copy = await ReadAsync<CompanyView>(imported);
        copy.Company.Id.Should().NotBe(id);
        copy.Company.Name.Should().Be("Freer");
    }

    [Fact]
    public async Task APlainGame_CannotClaimACompany()
    {
        using var factory = new DemoFactory(_saves);
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/games", new { scenario = Forest, party = Array.Empty<string>(), options = new { company = new { id = "x" } } }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task TheOfficeRoom_TwoSeatsVote_TheGmSeesTheCount_AndANewBoardClearsTheVotes()
    {
        using var factory = new DemoFactory(_saves);
        var client = factory.CreateClient();
        var id = (await ReadAsync<CompanyView>(await client.PostAsJsonAsync("/api/companies", new { name = "Voters" }, Token))).Company.Id;
        var room = await ReadAsync<OfficeRoomView>(await client.PostAsync($"/api/companies/{id}/room", null, Token));

        var summary = await client.GetFromJsonAsync<JsonElement>($"/api/rooms/{room.Code}", JsonDefaults.Options, Token);
        summary.GetProperty("kind").GetString().Should().Be("office");
        (await client.PostAsJsonAsync($"/api/rooms/{room.Code}/seats", new { displayName = "Ann" }, Token))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "an office is joined by its own route");

        var ann = await ReadAsync<OfficeJoinResponse>(await client.PostAsJsonAsync($"/api/rooms/{room.Code}/office/seats", new { displayName = "Ann" }, Token));
        var bob = await ReadAsync<OfficeJoinResponse>(await client.PostAsJsonAsync($"/api/rooms/{room.Code}/office/seats", new { displayName = "Bob" }, Token));
        ann.View.Board.Select(c => c.Scenario).Should().Equal(Forest);

        (await VoteAsync(client, room.Code, ann.SeatToken, Quarry)).StatusCode.Should().Be(HttpStatusCode.BadRequest, "only a contract of the board");
        (await VoteAsync(client, room.Code, ann.SeatToken, Forest)).StatusCode.Should().Be(HttpStatusCode.OK);
        var voted = await VoteAsync(client, room.Code, bob.SeatToken, Forest);
        (await ReadAsync<OfficePhoneView>(voted)).MyVote.Should().Be(Forest);
        await VoteAsync(client, room.Code, bob.SeatToken, Forest);

        var gm = await client.GetFromJsonAsync<OfficeRoomView>($"/api/companies/{id}/room", JsonDefaults.Options, Token);
        gm!.Tally.Should().ContainSingle().Which.Should().Be(new VoteCount(Forest, 2), "one vote per seat");
        gm.Seats.Select(s => s.Vote).Should().Equal(Forest, Forest);

        await client.PostAsync($"/api/companies/{id}/board/redraw", null, Token);
        gm = await client.GetFromJsonAsync<OfficeRoomView>($"/api/companies/{id}/room", JsonDefaults.Options, Token);
        gm!.Tally.Should().OnlyContain(v => v.Votes == 0, "drawn again: the votes start again");

        await VoteAsync(client, room.Code, ann.SeatToken, Forest);
        await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Forest }, Token);
        gm = await client.GetFromJsonAsync<OfficeRoomView>($"/api/companies/{id}/room", JsonDefaults.Options, Token);
        gm!.Seats.Should().OnlyContain(s => s.Vote == null, "launched: the votes start again");
        (await VoteAsync(client, room.Code, ann.SeatToken, Forest)).StatusCode.Should().Be(HttpStatusCode.Conflict, "no vote during a contract");
    }

    [Fact]
    public async Task TheOfficeView_OfAPhone_HoldsOnlyTheWhiteList()
    {
        using var factory = new DemoFactory(_saves);
        var client = factory.CreateClient();
        var id = (await ReadAsync<CompanyView>(await client.PostAsJsonAsync("/api/companies", new { name = "Watched" }, Token))).Company.Id;
        var code = (await ReadAsync<OfficeRoomView>(await client.PostAsync($"/api/companies/{id}/room", null, Token))).Code;
        var token = (await ReadAsync<OfficeJoinResponse>(await client.PostAsJsonAsync($"/api/rooms/{code}/office/seats", new { displayName = "Eve" }, Token))).SeatToken;

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/rooms/{code}/office");
        request.Headers.Authorization = new("Seat", token);
        var json = await (await client.SendAsync(request, Token)).Content.ReadFromJsonAsync<JsonElement>(Token);

        json.EnumerateObject().Select(p => p.Name).Should().BeSubsetOf(["code", "seat", "company", "rank", "inContract", "board", "myVote", "tally"]);
        json.GetProperty("board").EnumerateArray().Should().NotBeEmpty().And.AllSatisfy(card =>
            card.EnumerateObject().Select(p => p.Name).Should().BeSubsetOf(["scenario", "title", "rank", "kind", "lootLevel", "encounters", "minutes", "packs", "done", "affix", "roundLimit", "code"]));
        var text = json.GetRawText();
        text.Should().NotContainAny("party", "chronicle", "seed", "nodes", "narrative", "endConditions", "events");
    }

    private static Task<HttpResponseMessage> VoteAsync(HttpClient client, string code, string token, string scenario)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/rooms/{code}/office/vote") { Content = JsonContent.Create(new { scenario }) };
        request.Headers.Authorization = new("Seat", token);
        return client.SendAsync(request, Token);
    }

    [Fact]
    public async Task ABounty_PlayedByACompany_IsARankContract_WithTheStoreOfItsRank()
    {
        using var factory = new DemoFactory(_saves);
        var client = factory.CreateClient();
        var id = (await ReadAsync<CompanyView>(await client.PostAsJsonAsync("/api/companies", new { name = "Hunters", rule = "free", startRank = 1 }, Token))).Company.Id;

        // A first contract to make the party
        var game = (await ReadAsync<CompaniesEndpoints.LaunchResponse>(await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Forest }, Token))).Game.Id;
        await OkAsync(client.PutAsJsonAsync($"/api/games/{game}/preparation/adventurers", new { adventurer = "Mira" }, Token));
        await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/preparation/departure", null, Token)));
        await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/encounter/end-conditions/trail", null, Token)));
        await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/encounter/end-conditions/chest", null, Token)));
        var board = await ReadAsync<CompanyView>(await client.PatchAsJsonAsync($"/api/companies/{id}", new { rank = 2 }, Token));
        board.Board.Should().Contain(c => c.Scenario == Mill && c.Kind == "bounty" && c.Rank == 2 && c.LootLevel == "common");
        var gold = board.Company.Party!.Gold;

        var bounty = (await ReadAsync<CompaniesEndpoints.LaunchResponse>(await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Mill }, Token))).Game;
        bounty.State.Preparation.Should().BeNull();
        bounty.State.Campaign.CurrentNode.Should().Be(CompanyContract.ShopNode, "the Store of Rank 2 first");
        await AnswerAsync(client, bounty.Id, "explore");
        var played = await SettleAsync(client, await AnswerAsync(client, bounty.Id, "venture:0"));
        played.State.Campaign.CurrentNode.Should().Be("mill");
        played.State.Encounter.Should().NotBeNull();
        played = await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{bounty.Id}/encounter/end-conditions/chest", null, Token)));
        played.State.Ending.Should().Be("@currentStoryRound");

        var after = await client.GetFromJsonAsync<CompanyView>($"/api/companies/{id}", JsonDefaults.Options, Token);
        after!.Company.Chronicle[^1].Outcome.Should().Be(ChronicleOutcomes.Success, "the Bounty's last encounter was won");
        after.Company.Party!.Gold.Should().Be(gold + 40);
    }

    [Fact]
    public async Task AnAdventurerUnlockedInAContract_ComesBackToTheCompany_AndIsOfferedToTheNextOne()
    {
        using var factory = new DemoFactory(_saves);
        var client = factory.CreateClient();
        var id = (await ReadAsync<CompanyView>(await client.PostAsJsonAsync("/api/companies", new { name = "The Wardens" }, Token))).Company.Id;
        var launched = await ReadAsync<CompaniesEndpoints.LaunchResponse>(await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Forest }, Token));
        var game = launched.Game.Id;
        launched.Game.State.Preparation!.Adventurers.Select(a => a.Name).Should().Equal(["Mira", "Tobin"], "Wren is still to unlock");

        await OkAsync(client.PutAsJsonAsync($"/api/games/{game}/preparation/adventurers", new { adventurer = "Mira" }, Token));
        await OkAsync(client.PutAsJsonAsync($"/api/games/{game}/preparation/adventurers", new { adventurer = "Tobin" }, Token));
        var view = await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/preparation/departure", null, Token)));

        // The trail, read by an adjacent action: the Bandits are moved next to it, the second one by the GM
        view = await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/encounter/tokens/objective/activation?author=Mira", null, Token)));
        view.State.Encounter!.Combatants.Where(c => c.Family == "bandit").Select(c => c.Position).Should().BeEquivalentTo(new Cell?[] { new Cell(4, 1), new Cell(5, 1) });
        view.State.Campaign.CurrentNode.Should().Be("road");

        // Then won by ending a turn on it
        view = await OkAsync(client.PutAsJsonAsync($"/api/games/{game}/encounter/figures/adventurer:Mira/position", new { x = 5, y = 0 }, Token));
        for (var i = 0; i < 40 && view.State.Campaign.CurrentNode == "road"; i++)
        {
            view = view.State.Prompt is { } prompt
                ? await AnswerAsync(client, game, prompt.Kind == PromptKinds.AiCondition ? "no" : prompt.Options[0].Id)
                : await OkAsync(client.PostAsync($"/api/games/{game}/encounter/next-turn", null, Token));
        }

        view = await SettleAsync(client, view);
        view.State.Campaign.CurrentNode.Should().Be("camp", "ending a turn on the trail wins the road");
        view = await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/encounter/tokens/chest/activation?author=Tobin", null, Token)));
        view.State.Ending.Should().Be("@victory");

        var company = await client.GetFromJsonAsync<CompanyView>($"/api/companies/{id}", JsonDefaults.Options, Token);
        company!.Company.UnlockedAdventurers.Should().Equal("demo:adventurer/wren");

        // Ticked by hand on another company: offered when its party is made
        var other = (await ReadAsync<CompanyView>(await client.PostAsJsonAsync("/api/companies", new { name = "The Scouts" }, Token))).Company.Id;
        (await ReadAsync<CompanyView>(await client.PatchAsJsonAsync($"/api/companies/{other}", new { unlockedAdventurers = new[] { "demo:adventurer/wren" } }, Token)))
            .Company.UnlockedAdventurers.Should().Equal("demo:adventurer/wren");
        var next = await ReadAsync<CompaniesEndpoints.LaunchResponse>(await client.PostAsJsonAsync($"/api/companies/{other}/contracts", new { scenario = Forest }, Token));
        next.Game.State.Preparation!.Adventurers.Should().Contain(a => a.Name == "Wren" && !a.Hidden);
    }

    [Fact]
    public async Task ACompanyWithItsOptions_ShowsTheDeadline_AndGivesAContractUp_KeepingWhatWasFound()
    {
        using var factory = new DemoFactory(_saves);
        var client = factory.CreateClient();
        var created = await ReadAsync<CompanyView>(await client.PostAsJsonAsync("/api/companies",
            new { name = "The Hasty", options = new { deadline = true, returnEarly = true } }, Token));
        var id = created.Company.Id;
        created.Company.Options.Should().Be(new CompanyOptions { Deadline = true, ReturnEarly = true });
        created.Board.Should().ContainSingle().Which.RoundLimit.Should().Be(2 * ContractTerms.RoundsPerEncounter, "two encounters");

        var launched = await ReadAsync<CompaniesEndpoints.LaunchResponse>(await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = Forest }, Token));
        var game = launched.Game.Id;
        launched.Game.State.Options!.Company!.Should().Match<CompanyLaunch>(c => c.RoundLimit == 12 && c.ReturnEarly);
        await OkAsync(client.PutAsJsonAsync($"/api/games/{game}/preparation/adventurers", new { adventurer = "Mira" }, Token));
        await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/preparation/departure", null, Token)));
        var view = await SettleAsync(client, await OkAsync(client.PostAsync($"/api/games/{game}/encounter/end-conditions/chest", null, Token)));
        view.State.Campaign.CurrentNode.Should().Be("outpost");
        var gold = view.State.Campaign.Gold;
        view = await AnswerAsync(client, game, "explore");
        view.State.Prompt!.Options.Should().Contain(o => o.Id == "abandon");
        view = await AnswerAsync(client, game, "abandon");
        view.State.Ending.Should().Be("@abandoned");

        var after = await client.GetFromJsonAsync<CompanyView>($"/api/companies/{id}", JsonDefaults.Options, Token);
        after!.Company.Chronicle.Should().ContainSingle().Which.Outcome.Should().Be(ChronicleOutcomes.Abandoned);
        after.Company.Rank.Should().Be(1, "a contract given up counts as failed");
        after.Company.Party!.Gold.Should().Be(gold, "what was found is kept");
        after.Company.Party.Party.Should().OnlyContain(a => a.Xp == 5, "the chest's XP too");

        // The options change in the settings, for the next contracts
        var changed = await ReadAsync<CompanyView>(await client.PatchAsJsonAsync($"/api/companies/{id}", new { options = new { affixes = true } }, Token));
        changed.Company.Options.Should().Be(new CompanyOptions { Affixes = true });
        changed.Board.Should().OnlyContain(c => c.RoundLimit == null);
        (await client.GetFromJsonAsync<List<CompanySummary>>("/api/companies", JsonDefaults.Options, Token))!
            .Single(c => c.Id == id).Failures.Should().Be(1);
    }

    [Fact]
    public async Task AGeneratedContract_IsOnTheBoard_AndIsPlayedToItsConclusion()
    {
        using var factory = new DemoFactory(_saves);
        var client = factory.CreateClient();
        var created = await ReadAsync<CompanyView>(await client.PostAsJsonAsync("/api/companies",
            new { name = "The Wanderers", rule = "free", startRank = 2, options = new { generated = true } }, Token));
        var id = created.Company.Id;
        var card = created.Board.Should().ContainSingle(c => c.Kind == "generated").Subject;
        card.Code.Should().NotBeNull("the seed is shown at the table");
        card.Scenario.Should().Be(ContractGenerator.IdOf(2, card.Code!.Value));
        (await ReadAsync<CompanyView>(await client.GetAsync($"/api/companies/{id}", Token))).Board.Should().BeEquivalentTo(created.Board, "the same seed, the same board");

        var scenario = await client.GetFromJsonAsync<Scenario>($"/api/scenarios/generated/{card.Scenario.Split('/')[1]}", JsonDefaults.Options, Token);
        scenario!.Kind.Should().Be("crawl");
        var game = (await ReadAsync<CompaniesEndpoints.LaunchResponse>(await client.PostAsJsonAsync($"/api/companies/{id}/contracts", new { scenario = card.Scenario }, Token))).Game.Id;
        await OkAsync(client.PutAsJsonAsync($"/api/games/{game}/preparation/adventurers", new { adventurer = "Mira" }, Token));
        var view = await OkAsync(client.PostAsync($"/api/games/{game}/preparation/departure", null, Token));
        for (var i = 0; i < 60 && view.State.Status != GameStatus.Finished; i++)
        {
            if (view.State.Encounter is { Ended: false } encounter && view.State.Prompt?.Kind != PromptKinds.Continue)
            {
                var win = scenario.Nodes.Single(n => n.Id == encounter.Node).EndConditions.First(e => e.Kind == "win").Id;
                view = await OkAsync(client.PostAsync($"/api/games/{game}/encounter/end-conditions/{win}", null, Token));
                continue;
            }

            var prompt = view.State.Prompt!;
            view = await AnswerAsync(client, game, prompt.Kind == PromptKinds.Continue ? "continue"
                : prompt.Options.FirstOrDefault(o => o.Id == "explore")?.Id ?? prompt.Options.First(o => o.Id.StartsWith("venture:", StringComparison.Ordinal)).Id);
        }

        view.State.Ending.Should().Be("@victory");
        var after = await client.GetFromJsonAsync<CompanyView>($"/api/companies/{id}", JsonDefaults.Options, Token);
        after!.Company.Chronicle.Should().ContainSingle().Which.Should().Match<ChronicleEntry>(e =>
            e.Outcome == ChronicleOutcomes.Success && e.Scenario == card.Scenario && e.Encounters.Count == card.Encounters);
        after.Company.Party!.Gold.Should().BeGreaterThanOrEqualTo(50, "the conclusion's bonus");
    }

    [Fact]
    public void TheStoreOfARank_SellsUpToItsLootLevel()
    {
        var store = CompanyContract.StoreForRank(3);
        store.Items.Single().Tiers.Should().Equal("mundane", "common", "uncommon");
        store.Unique!.Tier.Should().Be("uncommon");
        CompanyContract.StoreForRank(7).Unique!.Tier.Should().Be("rare");
    }

    /// <summary>Answers every "continue" until the game asks something else.</summary>
    private static async Task<GameView> SettleAsync(HttpClient client, GameView view)
    {
        for (var i = 0; i < 20 && view.State.Prompt?.Kind == PromptKinds.Continue; i++)
        {
            view = await AnswerAsync(client, view.Id, "continue");
        }

        return view;
    }

    private static Task<GameView> AnswerAsync(HttpClient client, string game, string option) =>
        OkAsync(client.PostAsJsonAsync($"/api/games/{game}/answer", new { option }, Token));

    private static async Task<GameView> OkAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<GameView>(JsonDefaults.Options, Token))!;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<T>(JsonDefaults.Options, Token))!;
    }
}
