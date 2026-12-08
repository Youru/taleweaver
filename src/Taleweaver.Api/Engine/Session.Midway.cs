using System.Text.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Engine;

/// <summary>
/// A game started midway (midway-start-spec): the GM copies the Adventure Sheet and the party, picks the step where the
/// players stopped, and the game enters it as if it had come there. The sheet is trusted: no budget, only notices.
/// </summary>
internal sealed partial class Session
{
    private static class MidwayErrors
    {
        public static Error UnknownNode(string? node) => Error.NotFound("Midway.UnknownNode", $"No step '{node}' in this scenario.");

        public static Error NotAnEncounter(string? node) => Error.Validation("Midway.NotAnEncounter", $"'{node}' is not an encounter.");

        public static Error UnknownItem(string id) => Error.NotFound("Midway.UnknownItem", $"No item '{id}' in the packs of this game.");

        public static Error UnknownDiscipline(string id) => Error.NotFound("Midway.UnknownDiscipline", $"No Discipline '{id}' in the packs of this game.");

        public static Error UnknownUpgrade(string id) => Error.NotFound("Midway.UnknownUpgrade", $"No Item Upgrade '{id}' in the packs of this game.");

        public static Error NoSheet => Error.Validation("Midway.NoSheet", "Nothing to write on the sheet.");

        public static Error NegativeXp => Error.Validation("Midway.NegativeXp", "XP cannot be negative.");

        public static readonly Error NotMidway = Error.Conflict("Midway.NotMidway", "This game was not started midway.");
    }

    /// <summary>The most adventurers an Adventure Sheet holds (rulebook ch. 4).</summary>
    public const int SheetSlots = 10;

    private const string MidwayNode = "@midway";

    private void StartMidwayPreparation()
    {
        var preparation = new PartyPreparation { Midway = true, HiddenShown = true };
        PartyRules.Describe(preparation, null, Catalog);
        preparation.Max = SheetSlots;
        State.Preparation = preparation;
        CheckMidway();
    }

    private Result ExecuteMidway(GameCommand command) => command.Type switch
    {
        GameCommands.ChooseEntryNode => ChooseEntryNode(command.Node),
        GameCommands.SetLastEncounter => SetLastEncounter(command.Node),
        GameCommands.SetSheet => SetSheet(command.Sheet),
        GameCommands.SetAdventurerSheet => SetAdventurerSheet(command.AdventurerSheet),
        GameCommands.RemoveAdventurer => RemoveSheetAdventurer(command.Instance),
        GameCommands.SetActiveGroup => Checked(SetActiveGroup(command.Adventurers)),
        GameCommands.SetOut => SetOutMidway(),
        _ => PreparationErrors.Preparing,
    };

    private Result Checked(Result result)
    {
        CheckMidway();
        return result;
    }

    private Result ChooseEntryNode(string? id)
    {
        if (Campaign.Nodes.FirstOrDefault(n => n.Id == id) is not { } node)
        {
            return MidwayErrors.UnknownNode(id);
        }

        State.Preparation!.EntryNode = node.Id;
        return Checked(Result.Success());
    }

    /// <summary>The encounter played before the entry: what "lastEncounter" reads (conditional starting zones…).</summary>
    private Result SetLastEncounter(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            State.Preparation!.LastEncounter = null;
            return Checked(Result.Success());
        }

        if (Campaign.Nodes.FirstOrDefault(n => n.Id == id) is not { } node)
        {
            return MidwayErrors.UnknownNode(id);
        }

        if (!node.IsEncounter)
        {
            return MidwayErrors.NotAnEncounter(id);
        }

        State.Preparation!.LastEncounter = node.Id;
        return Checked(Result.Success());
    }

    private Result SetSheet(MidwaySheet? sheet)
    {
        if (sheet is null)
        {
            return MidwayErrors.NoSheet;
        }

        var campaign = State.Campaign;
        if (sheet.UnlockedUpgrades?.FirstOrDefault(id => Catalog.FindUpgrade(id) is null) is { } upgrade)
        {
            return MidwayErrors.UnknownUpgrade(upgrade);
        }

        if (sheet.Stash?.FirstOrDefault(id => Catalog.FindItem(id) is null) is { } unknown)
        {
            return MidwayErrors.UnknownItem(unknown);
        }

        if (sheet.Achievements?.FirstOrDefault(a => a.Adventurer is not null && Member(a.Adventurer) is null) is { } orphan)
        {
            return PartyErrors.UnknownAdventurer(orphan.Adventurer);
        }

        if (sheet.Gold is { } gold)
        {
            campaign.Gold = Math.Max(0, gold);
        }

        foreach (var (name, value) in sheet.Variables ?? new Dictionary<string, JsonElement?>())
        {
            if (value is { } set && set.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.False))
            {
                campaign.Variables[name] = set;
            }
            else
            {
                campaign.Variables.Remove(name);
            }
        }

        if (sheet.Achievements is { } achievements)
        {
            // Recorded on its encounter, so that the encounter does not offer it again
            campaign.Achievements = achievements.Select(a =>
            {
                var node = Campaign.Nodes.FirstOrDefault(n => n.Achievements.Any(x => x.Id == a.Id));
                var card = node?.Achievements.First(x => x.Id == a.Id);
                return new CompletedAchievement
                {
                    Id = a.Id,
                    Scenario = Scenario.Id,
                    Node = node?.Id ?? MidwayNode,
                    Adventurer = a.Adventurer is null ? "" : Member(a.Adventurer)!.Name,
                    Name = card?.Name.ToDictionary(n => n.Key, n => n.Value),
                };
            }).ToList();
        }

        if (sheet.UnlockedUpgrades is { } upgrades)
        {
            campaign.UnlockedUpgrades = upgrades.Distinct().ToList();
        }

        if (sheet.RevealedHiddenCards is { } cards)
        {
            campaign.RevealedHiddenCards = cards.Distinct().ToList();
        }

        if (sheet.Stash is { } stash)
        {
            Forget(campaign.Stash);
            campaign.Stash = stash.Select(OwnedFromSheet).ToList();
        }

        return Checked(Result.Success());
    }

    private Result SetAdventurerSheet(AdventurerSheet? sheet)
    {
        var preparation = State.Preparation!;
        var named = PartyRules.NameIn(preparation, Catalog, sheet?.Adventurer);
        if (!named.IsSuccess)
        {
            return named.Error!;
        }

        if (sheet!.Xp is < 0)
        {
            return MidwayErrors.NegativeXp;
        }

        if (sheet.Equipped?.Concat(sheet.Pack ?? []).FirstOrDefault(id => Catalog.FindItem(id) is null) is { } item)
        {
            return MidwayErrors.UnknownItem(item);
        }

        if (sheet.Disciplines?.FirstOrDefault(id => Catalog.FindDiscipline(id) is null) is { } discipline)
        {
            return MidwayErrors.UnknownDiscipline(discipline);
        }

        var party = State.Campaign.Party;
        var member = Member(named.Value);
        if (member is null)
        {
            if (party.Count >= preparation.Max)
            {
                return PartyRules.Errors.TooMany(preparation.Max);
            }

            member = new AdventurerState { Name = named.Value };
            party.Add(member);
            if (Catalog.FindAdventurer(named.Value) is { Hidden: true } card && !State.Campaign.UnlockedAdventurers.Contains(card.Id))
            {
                State.Campaign.UnlockedAdventurers.Add(card.Id);
            }
        }

        var unspent = sheet.Xp ?? member.Xp - member.Disciplines.Sum(d => d.Xp);
        if (sheet.Disciplines is { } ids)
        {
            member.Disciplines = [];
            foreach (var id in PartyRules.InOrder(Catalog, ids.Distinct()))
            {
                var cost = DisciplineRules.Cost(Catalog, member.Disciplines.Select(d => d.Id), Catalog.FindDiscipline(id)) ?? 0;
                member.Disciplines.Add(new LearnedDiscipline { Id = id, Xp = cost });
            }
        }

        // The engine keeps the XP earned; the sheet says what is left once the Disciplines are bought
        member.Xp = unspent + member.Disciplines.Sum(d => d.Xp);
        if (sheet.Equipped is { } equipped)
        {
            Forget(member.Equipped);
            member.Equipped = equipped.Select(OwnedFromSheet).ToList();
        }

        if (sheet.Pack is { } pack)
        {
            Forget(member.Pack);
            member.Pack = pack.Select(OwnedFromSheet).ToList();
        }

        member.Injured = sheet.Injured ?? member.Injured;
        member.Unselectable = sheet.Unselectable ?? member.Unselectable;
        if (member.Injured || member.Unselectable)
        {
            State.Campaign.ActiveGroup?.Remove(member.Name);
        }

        return Checked(Result.Success());
    }

    private Result RemoveSheetAdventurer(string? name)
    {
        if (Member(name) is not { } member)
        {
            return PartyErrors.UnknownAdventurer(name);
        }

        Forget(member.Equipped);
        Forget(member.Pack);
        State.Campaign.Party.Remove(member);
        State.Campaign.ActiveGroup?.Remove(member.Name);
        State.Campaign.Achievements.RemoveAll(a => a.Adventurer == member.Name);
        if (Catalog.FindAdventurer(member.Name) is { } card)
        {
            State.Campaign.UnlockedAdventurers.Remove(card.Id);
        }

        return Checked(Result.Success());
    }

    private OwnedItem OwnedFromSheet(string id)
    {
        State.Campaign.Items.Add(id);
        return new OwnedItem { Id = NewItemId(), Item = id, Source = "sheet" };
    }

    /// <summary>Items taken off the sheet leave the party's list of cards too (one copy each).</summary>
    private void Forget(IEnumerable<OwnedItem> owned)
    {
        foreach (var item in owned.Where(o => o.Item is not null))
        {
            State.Campaign.Items.Remove(item.Item!);
        }
    }

    /// <summary>What still prevents the departure, and what the GM is told without being stopped.</summary>
    private void CheckMidway()
    {
        var preparation = State.Preparation!;
        var campaign = State.Campaign;
        preparation.Choices = campaign.Party.Select(a => new PartyChoice { Adventurer = a.Name }).ToList();
        var entry = Campaign.Nodes.FirstOrDefault(n => n.Id == preparation.EntryNode);
        preparation.Missing = entry is null ? MidwayCodes.NoEntryNode
            : campaign.Party.Count == 0 ? PartyRules.Errors.TooFew.Code
            : null;
        var notices = new List<string>();
        var selectable = campaign.Party.Count(a => !a.Injured && !a.Unselectable);
        if (selectable > ActiveGroupSize && campaign.ActiveGroup is not { Count: > 0 })
        {
            notices.Add(MidwayCodes.ChooseActiveGroup);
        }

        if (entry?.KeepBoardFrom is not null)
        {
            notices.Add(MidwayCodes.KeptBoard);
        }

        preparation.Notices = notices;
    }

    private Result SetOutMidway()
    {
        var preparation = State.Preparation!;
        CheckMidway();
        if (preparation.Missing is { } missing)
        {
            return missing == MidwayCodes.NoEntryNode ? MidwayErrors.UnknownNode(preparation.EntryNode) : PartyRules.Errors.TooFew;
        }

        var entry = preparation.EntryNode!;
        var campaign = State.Campaign;
        campaign.VisitedNodes = preparation.LastEncounter is { } last ? [last] : [];
        State.Preparation = null;
        UpdateAdventurerStats();
        Log("midwayStart", args: Args(("node", entry), ("adventurers", string.Join(", ", campaign.Party.Select(a => a.Name)))));
        GoToNode(entry);
        return Result.Success();
    }
}
