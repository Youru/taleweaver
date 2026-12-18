using AwesomeAssertions;
using Taleweaver.Api.Storage;

namespace Taleweaver.UnitTests.Storage;

public sealed class AtomicFileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "taleweaver-atomic-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task WritersOfTheSameFile_TakeTurns()
    {
        var path = Path.Combine(_folder, "game.json");

        var writes = Enumerable.Range(0, 40)
            .Select(i => Task.Run(() => AtomicFile.WriteJsonAsync(path, new { Value = i }, CancellationToken.None)));
        await Task.WhenAll(writes);

        Directory.GetFiles(_folder).Should().ContainSingle();
    }
}
