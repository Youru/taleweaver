using System.Text.Json;
using Taleweaver.Api.Common;

namespace Taleweaver.Api.Engine;

/// <summary>
/// The Adventure Sheet of another game (a save, or the export of an Act's end), to start midway from it
/// (midway-start-spec §3.5). Only what the sheet holds: neither the history, nor the encounter, nor the boards.
/// </summary>
public sealed record MidwayImport
{
    /// <summary>The scenario it was played in: another one's steps and own values mean nothing here.</summary>
    public required string Scenario { get; init; }

    public required CampaignState Campaign { get; init; }

    /// <summary>What is kept of a file's campaign; null when nobody is in its party. A file may leave any list out.</summary>
    public static MidwayImport? From(string? scenario, CampaignState? campaign)
    {
        if (string.IsNullOrEmpty(scenario) || campaign?.Party is not { Count: > 0 })
        {
            return null;
        }

        var copy = JsonSerializer.Deserialize<CampaignState>(JsonSerializer.Serialize(campaign, JsonDefaults.Options), JsonDefaults.Options)!;
        return new MidwayImport
        {
            Scenario = scenario,
            Campaign = new CampaignState
            {
                CurrentNode = copy.CurrentNode,
                VisitedNodes = copy.VisitedNodes ?? [],
                Gold = Math.Max(0, copy.Gold),
                Party = copy.Party.Select(Rested).ToList(),
                Stash = copy.Stash ?? [],
                Unassigned = copy.Unassigned ?? [],
                RevealedHiddenCards = copy.RevealedHiddenCards ?? [],
                AttemptedScenarios = copy.AttemptedScenarios ?? [],
                Variables = copy.Variables ?? [],
                ActiveGroup = copy.ActiveGroup,
                StoreUniques = copy.StoreUniques ?? [],
                SideQuestsAttempted = copy.SideQuestsAttempted ?? [],
                StoryRoundsLeft = copy.StoryRoundsLeft ?? [],
                BountiesCompleted = copy.BountiesCompleted ?? [],
                BountiesAttempted = copy.BountiesAttempted ?? [],
                BountyStoryRounds = copy.BountyStoryRounds ?? [],
                UnlockedUpgrades = copy.UnlockedUpgrades ?? [],
                UnlockedAdventurers = copy.UnlockedAdventurers ?? [],
                Achievements = copy.Achievements ?? [],
                FreeRespecs = copy.FreeRespecs ?? [],
            },
        };
    }

    /// <summary>The adventurer at the start of a step: neither Damage, nor SP, nor Exhausted cards.</summary>
    private static AdventurerState Rested(AdventurerState member) => new()
    {
        Name = member.Name,
        Xp = Math.Max(0, member.Xp),
        Injured = member.Injured,
        Unselectable = member.Unselectable,
        Disciplines = member.Disciplines ?? [],
        Equipped = member.Equipped ?? [],
        Pack = member.Pack ?? [],
        Conduits = member.Conduits ?? [],
    };
}
