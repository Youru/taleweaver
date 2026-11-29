using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.HttpResults;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Storage;

namespace Taleweaver.Api.Features.Scenarios;

/// <summary>
/// Creates or replaces a scenario of the workshop ("homebrew:scenario/&lt;name&gt;"). An official scenario is written
/// only when its correction is allowed (ContentOptions.EditOfficialScenarios): in place, in its own layout, never
/// created. Returns the consistency report, so that the editor shows what is left to fix.
/// </summary>
public static partial class SaveScenario
{
    public static class Errors
    {
        public static Error IdMismatch(string expected) =>
            Error.Validation("Scenarios.IdMismatch", $"The scenario id must be '{expected}'.");

        public static Error NotCorrectable(string id) =>
            Error.Forbidden("Scenarios.NotCorrectable", $"'{id}' is an official scenario: it is read only here.");

        public static Error BadName(string name) =>
            Error.Validation("Scenarios.BadName", $"'{name}': only lower-case letters, digits and dashes.");
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex NamePattern();

    public sealed class Handler(IContentStore store, CatalogProvider catalogs)
    {
        public async Task<Result<ScenarioReport>> Handle(string pack, string name, Scenario scenario, CancellationToken cancellationToken)
        {
            if (!NamePattern().IsMatch(name) || !NamePattern().IsMatch(pack))
            {
                return Errors.BadName(NamePattern().IsMatch(name) ? pack : name);
            }

            var id = $"{pack}:scenario/{name}";
            if (scenario.Id != id)
            {
                return Errors.IdMismatch(id);
            }

            if (pack != Scenario.HomebrewPack
                && !(await store.ListScenariosAsync(cancellationToken)).Any(s => s.Id == id && s.Correctable))
            {
                return Errors.NotCorrectable(id);
            }

            await store.SaveScenarioAsync(scenario, cancellationToken);
            return ScenarioChecker.Check(scenario, await catalogs.GetAsync(cancellationToken));
        }
    }

    public static void Map(RouteGroupBuilder group) =>
        group.MapPut("/{pack}/{name}", async Task<Results<Ok<ScenarioReport>, ProblemHttpResult>> (
                string pack, string name, Scenario scenario, Handler handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(pack, name, scenario, cancellationToken);
                return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
            })
            .WithValidation<Scenario>()
            .WithName("SaveScenario");
}
