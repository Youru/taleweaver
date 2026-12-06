using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Taleweaver.Api.Common;
using Taleweaver.Api.Features.Games;

namespace Taleweaver.Api.Features.Companies;

/// <summary>The Crawl tab (crawl-spec §3 bis): companies, their board of contracts, the launch of a contract.</summary>
public static class CompaniesEndpoints
{
    public sealed record CreateRequest(string Name, string? Rule = null, int? StartRank = null, CompanyOptions? Options = null);

    /// <param name="UnlockedAdventurers">The company's unlocked adventurers, the whole list (catalogue ids).</param>
    /// <param name="Options">The palier C options (crawl-spec C2, C3, C6), all of them; null leaves them as they are.</param>
    public sealed record UpdateRequest(string? Name = null, int? Rank = null, bool? Archived = null, IReadOnlyList<string>? UnlockedAdventurers = null,
        CompanyOptions? Options = null);

    public sealed record LaunchRequest(string Scenario);

    public sealed record LaunchResponse(CompanyView Company, GameView Game);

    public sealed class CreateValidator : AbstractValidator<CreateRequest>
    {
        public CreateValidator()
        {
            RuleFor(r => r.Name).NotEmpty().MaximumLength(60);
        }
    }

    public sealed class UpdateValidator : AbstractValidator<UpdateRequest>
    {
        public UpdateValidator()
        {
            RuleFor(r => r.Name).MaximumLength(60);
        }
    }

    public static IServiceCollection AddCompaniesFeature(this IServiceCollection services) =>
        services.AddSingleton<CompanyStore>()
            .AddSingleton<IContractSource, CrawlScenarioSource>()
            .AddSingleton<IContractSource, BountyScenarioSource>()
            .AddSingleton<ContractCatalog>()
            .AddSingleton<GeneratedContracts>()
            .AddSingleton<CompanySettler>()
            .AddSingleton<IGameObserver>(sp => sp.GetRequiredService<CompanySettler>())
            .AddScoped<CompanyService>();

    public static IEndpointRouteBuilder MapCompaniesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/companies").WithTags("Companies");

        group.MapGet("/", async (CompanyService service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.ListAsync(cancellationToken)))
            .WithName("ListCompanies");

        // The Ranks offered by the enabled packs, for a new company (not the contracts themselves: the board draws them)
        group.MapGet("/ranks", async (ContractCatalog contracts, CancellationToken cancellationToken) =>
                TypedResults.Ok((await contracts.AllAsync(cancellationToken)).Select(c => c.Rank).Distinct().Order().ToList()))
            .WithName("ListContractRanks");

        group.MapPost("/", async Task<Results<Created<CompanyView>, ProblemHttpResult>> (CreateRequest request, CompanyService service, CancellationToken cancellationToken) =>
            {
                var result = await service.CreateAsync(request.Name, request.Rule, request.StartRank, cancellationToken, request.Options);
                return result.IsSuccess ? TypedResults.Created($"/api/companies/{result.Value.Company.Id}", result.Value) : result.Error!.ToProblem();
            })
            .WithValidation<CreateRequest>()
            .WithName("CreateCompany");

        group.MapGet("/{id}", async Task<Results<Ok<CompanyView>, ProblemHttpResult>> (string id, CompanyService service, CancellationToken cancellationToken) =>
                ToResponse(await service.GetAsync(id, cancellationToken)))
            .WithName("GetCompany");

        group.MapPatch("/{id}", async Task<Results<Ok<CompanyView>, ProblemHttpResult>> (string id, UpdateRequest request, CompanyService service, CancellationToken cancellationToken) =>
                ToResponse(await service.UpdateAsync(id, request.Name, request.Rank, request.Archived, cancellationToken, request.UnlockedAdventurers, request.Options)))
            .WithValidation<UpdateRequest>()
            .WithName("UpdateCompany");

        group.MapPost("/{id}/board/redraw", async Task<Results<Ok<CompanyView>, ProblemHttpResult>> (string id, CompanyService service, CancellationToken cancellationToken) =>
                ToResponse(await service.RedrawAsync(id, cancellationToken)))
            .WithName("RedrawContracts");

        group.MapPost("/{id}/contracts", async Task<Results<Created<LaunchResponse>, ProblemHttpResult>> (string id, LaunchRequest request, CompanyService service, CancellationToken cancellationToken) =>
            {
                var result = await service.LaunchAsync(id, request.Scenario, cancellationToken);
                return result.IsSuccess
                    ? TypedResults.Created($"/api/games/{result.Value.Game.Id}", new LaunchResponse(result.Value.Company, GameView.Of(result.Value.Game)))
                    : result.Error!.ToProblem();
            })
            .WithName("LaunchContract");

        group.MapGet("/{id}/export", async Task<Results<FileContentHttpResult, ProblemHttpResult>> (string id, CompanyService service, CancellationToken cancellationToken) =>
            {
                if (await service.FindAsync(id, cancellationToken) is not { } company)
                {
                    return CompanyService.Errors.NotFound(id).ToProblem();
                }

                var name = $"company-{new string(company.Name.Where(char.IsAsciiLetterOrDigit).Take(30).ToArray())}-{company.UpdatedAt:yyyyMMdd-HHmm}.json";
                return TypedResults.File(JsonSerializer.SerializeToUtf8Bytes(company, JsonDefaults.FileOptions), "application/json", name);
            })
            .WithName("ExportCompany");

        group.MapPost("/import", async Task<Results<Created<CompanyView>, ProblemHttpResult>> (Company company, CompanyService service, CancellationToken cancellationToken) =>
            {
                var result = await service.ImportAsync(company, cancellationToken);
                return result.IsSuccess ? TypedResults.Created($"/api/companies/{result.Value.Company.Id}", result.Value) : result.Error!.ToProblem();
            })
            .WithName("ImportCompany");

        group.MapDelete("/{id}", async Task<Results<NoContent, ProblemHttpResult>> (string id, CompanyService service, CancellationToken cancellationToken) =>
                await service.DeleteAsync(id, cancellationToken) ? TypedResults.NoContent() : CompanyService.Errors.NotFound(id).ToProblem())
            .WithName("DeleteCompany");

        OfficeRoom.Map(app);
        return app;
    }

    private static Results<Ok<CompanyView>, ProblemHttpResult> ToResponse(Result<CompanyView> result) =>
        result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error!.ToProblem();
}
