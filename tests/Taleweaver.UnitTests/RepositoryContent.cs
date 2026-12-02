using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Storage;

namespace Taleweaver.UnitTests;

/// <summary>The real content of the repository (packs/, scenarios/), read once for all the tests.</summary>
public static class RepositoryContent
{
    private static readonly Lazy<Task<Catalog>> SharedCatalog = new(async () => new Catalog(PackSelection.Choose(await CreateStore().GetPacksAsync(CancellationToken.None), []).Enabled));

    public static string Root => ContentRoot.Path ?? throw new InvalidOperationException(ContentRoot.Missing);

    public static JsonContentStore CreateStore(string? root = null)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(root ?? Root);
        return new JsonContentStore(Options.Create(new ContentOptions { RootPath = root ?? Root }), environment);
    }

    public static Task<Catalog> CatalogAsync() => SharedCatalog.Value;

    private static readonly Lazy<Task<Catalog>> SharedBaseCatalog = new(async () => new Catalog(PackSelection.Choose(await CreateStore().GetPacksAsync(CancellationToken.None), ["um1"]).Enabled));

    /// <summary>
    /// The base box alone: a playthrough that checks what the book spawns must not draw an expansion's public
    /// Variation (BE2's Itlum Infused Cave Sickles join the deck as soon as the pack is enabled).
    /// </summary>
    public static Task<Catalog> BaseCatalogAsync() => SharedBaseCatalog.Value;

    public static async Task<Scenario> BlightAsync() =>
        await CreateStore().GetScenarioAsync("um1:scenario/blight-of-rhamsted", CancellationToken.None)
        ?? throw new InvalidOperationException("Blight of Rhamsted not found.");
}
