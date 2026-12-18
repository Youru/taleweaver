using Microsoft.Extensions.Options;
using Taleweaver.Api.Common;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Storage;

namespace Taleweaver.UnitTests.Storage;

/// <summary>The copies of a game: an evening lost to a damaged file or a wrong move can be taken back.</summary>
public sealed class JsonGameStoreTests : IDisposable
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 14, 20, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly string _folder = Directory.CreateTempSubdirectory("taleweaver-store-").FullName;
    private readonly Clock _clock = new();
    private readonly JsonGameStore _store;

    public JsonGameStoreTests() => _store = new JsonGameStore(Options.Create(new ContentOptions { SavesPath = _folder }), _clock);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Game Numbered(int seed) => new() { Id = "abc", Scenario = "hb:scenario/x", Party = [], Seed = seed, State = new GameState { Scenario = "hb:scenario/x", Campaign = new CampaignState() } };

    private async Task<List<int>> CopiesAsync() => (await _store.BackupsAsync("abc", Token)).Select(b => b.Game.Seed).ToList();

    [Fact]
    public async Task ACopy_IsMadeAtMostOncePerHour_OfTheStateBeforeTheChange()
    {
        await _store.SaveAsync(Numbered(1), Token);
        await _store.SaveAsync(Numbered(2), Token);
        _clock.Now += TimeSpan.FromMinutes(30);
        await _store.SaveAsync(Numbered(3), Token);
        _clock.Now += TimeSpan.FromDays(7);
        await _store.SaveAsync(Numbered(4), Token);

        (await CopiesAsync()).Should().Equal(3, 1);
    }

    [Fact]
    public async Task ASave_SurvivesTheGameBeingRead()
    {
        // Windows refuses to replace a file open elsewhere: the list of the games, another program
        await _store.SaveAsync(Numbered(1), Token);
        Task saving;
        await using (File.OpenRead(Path.Combine(_folder, "abc.json")))
        {
            saving = _store.SaveAsync(Numbered(2), Token);
            await Task.Delay(50, Token);
        }

        await saving;

        (await _store.GetAsync("abc", Token))!.Seed.Should().Be(2);
    }

    [Fact]
    public async Task OnlyTheLastTen_AreKept()
    {
        for (var i = 0; i < 15; i++)
        {
            await _store.SaveAsync(Numbered(i), Token);
            _clock.Now += TimeSpan.FromHours(2);
        }

        (await CopiesAsync()).Should().Equal(Enumerable.Range(4, 10).Reverse());
    }

    [Fact]
    public async Task ADamagedGame_IsListedAsItsLastCopyHasIt_WithTheOthers()
    {
        await _store.SaveAsync(Numbered(1), Token);
        await _store.SaveAsync(Numbered(2), Token);
        await _store.SaveAsync(Numbered(7) with { Id = "other" }, Token);
        await File.WriteAllTextAsync(Path.Combine(_folder, "abc.json"), "{ \"id\": ", Token);

        (await _store.ListAsync(Token)).Select(g => g.Seed).Should().BeEquivalentTo([1, 7]);
    }

    [Fact]
    public async Task ADeletedGame_TakesItsCopiesWithIt_AndAKeyNeverLeavesTheFolder()
    {
        await _store.SaveAsync(Numbered(1), Token);
        await _store.SaveAsync(Numbered(2), Token);

        (await _store.GetBackupAsync("abc", "../../abc", Token)).Should().BeNull();
        (await _store.DeleteAsync("abc", Token)).Should().BeTrue();
        (await CopiesAsync()).Should().BeEmpty();
    }
}
