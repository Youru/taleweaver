using Microsoft.AspNetCore.Http.HttpResults;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Games;

namespace Taleweaver.Api.Features.Encounters;

/// <summary>The GM reads a Curiously Hidden Rule that no event reads by itself: its text, then its actions.</summary>
public static class ReadHiddenRule
{
    public static void Map(RouteGroupBuilder group) =>
        group.MapPost("/hidden-rules/{rule}/reading", async Task<Results<Ok<GameView>, ProblemHttpResult>> (
                string id, string rule, string? author, GameRunner runner, CancellationToken cancellationToken) =>
                (await runner.ExecuteAsync(id, GameCommand.ReadHiddenRule(rule, author), cancellationToken)).ToResponse())
            .WithName("ReadHiddenRule");
}
