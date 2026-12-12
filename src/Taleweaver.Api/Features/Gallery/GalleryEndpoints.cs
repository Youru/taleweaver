using Microsoft.AspNetCore.Http.HttpResults;
using Taleweaver.Api.Common;
using Taleweaver.Api.Features.Games;

namespace Taleweaver.Api.Features.Gallery;

/// <summary>
/// The gallery: every picture of the game on the GM's computer, and those a game uses now on the GM's tablet too.
/// Never a phone's nor a table screen's (the routes are not in their white lists): it names every secret.
/// </summary>
public static class GalleryEndpoints
{
    public static IServiceCollection AddGalleryFeature(this IServiceCollection services) =>
        services.AddSingleton<GalleryCatalog>().AddSingleton<GamePictures>();

    public static IEndpointRouteBuilder MapGalleryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gallery", async Task<Ok<IReadOnlyList<GalleryPicture>>> (GalleryCatalog gallery, CancellationToken cancellationToken) =>
                TypedResults.Ok(await gallery.AllAsync(cancellationToken)))
            .WithTags("Gallery")
            .WithName("GetGallery");
        app.MapGet("/api/games/{id}/pictures", async Task<Results<Ok<IReadOnlyList<GalleryPicture>>, ProblemHttpResult>> (
                string id, GameRunner runner, GamePictures pictures, CancellationToken cancellationToken) =>
            {
                var game = await runner.LoadAsync(id, cancellationToken);
                return game.IsSuccess ? TypedResults.Ok(await pictures.OfAsync(game.Value, cancellationToken)) : game.Error!.ToProblem();
            })
            .WithTags("Gallery")
            .WithName("GetGamePictures");
        return app;
    }
}
