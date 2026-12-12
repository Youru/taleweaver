using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Games;
using Taleweaver.Api.Features.Rooms;
using Taleweaver.Api.Storage;

namespace Taleweaver.Api.Features.Gallery;

/// <summary>
/// The pictures a game uses now: its party and what they hold, the Hidden Cards revealed (not the combatants of past
/// fights), the encounter on the table.
/// Here "hidden" is what the players have not seen (under the fog), not what is secret in the box.
/// </summary>
public sealed class GamePictures(GalleryCatalog gallery, CatalogProvider catalogs, IContentStore content, RoomNotifier notifier)
{
    public async Task<IReadOnlyList<GalleryPicture>> OfAsync(Game game, CancellationToken cancellationToken)
    {
        var catalog = await catalogs.GetAsync(cancellationToken);
        // Projected as for a screen of the table: what is under the fog is not in it
        var seen = (await notifier.ViewAsync(game, null, null, [], cancellationToken)).Encounter;
        var scenario = await content.GetScenarioAsync(game.State.Bounty?.Scenario ?? game.Scenario, cancellationToken);
        var used = Of(game.State, seen, scenario, catalog);
        return (await gallery.AllAsync(cancellationToken))
            .Where(p => used.ContainsKey(p.Image))
            .Select(p => p with { Hidden = !used[p.Image] })
            .ToList();
    }

    /// <summary>The front pictures in use, and whether the players have seen each.</summary>
    public static IReadOnlyDictionary<string, bool> Of(GameState state, PlayerEncounter? seen, Scenario? scenario, Catalog catalog)
    {
        var used = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        void Use(string? image, bool shown = true)
        {
            if (image is not null) used[image] = shown || used.GetValueOrDefault(image);
        }

        void UseInitiative(string card, bool shown) =>
            Use(catalog.Packs.SelectMany(p => p.InitiativeCards).LastOrDefault(c => c.Id == card)?.Image, shown);

        void UsePortrait(string family, bool shown)
        {
            foreach (var pack in catalog.Packs)
            {
                Use(pack.Manifest.Portraits.GetValueOrDefault(family), shown);
            }
        }

        var campaign = state.Campaign;
        foreach (var member in campaign.Party)
        {
            var card = catalog.FindAdventurer(member.Name);
            Use(card?.Image);
            UsePortrait(card?.Figure ?? member.Name.ToLowerInvariant().Replace(' ', '-'), true);
            foreach (var discipline in member.Disciplines)
            {
                Use(catalog.FindDiscipline(discipline.Id)?.Image);
            }
        }

        foreach (var owned in campaign.Party.SelectMany(m => m.Equipped.Concat(m.Pack)).Concat(campaign.Stash).Concat(campaign.Unassigned))
        {
            Use(catalog.FindItem(owned.Item)?.Image);
            foreach (var upgrade in owned.Upgrades)
            {
                Use(catalog.FindUpgrade(upgrade)?.Image);
            }
        }

        // A combatant revealed in an earlier fight is no longer in play: those of this one come with the encounter
        var fighters = catalog.Packs.SelectMany(p => p.Combatants.Select(c => c.Image).Concat(p.InitiativeCards.Select(c => c.Image)))
            .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, image) in campaign.RevealedHiddenCards.SelectMany(catalog.HiddenCard).Where(card => !fighters.Contains(card.Image)))
        {
            Use(image);
        }

        if (state.Encounter is not { Ended: false } encounter)
        {
            return used;
        }

        var inView = seen?.Combatants.Select(c => c.Instance).ToHashSet() ?? [];
        foreach (var combatant in encounter.Combatants.Where(c => !c.Defeated))
        {
            var shown = inView.Contains(combatant.Instance);
            Use(catalog.FindCombatant(combatant.Card)?.Image, shown);
            UsePortrait(combatant.Family, shown);
            combatant.InitiativeCards.ForEach(card => UseInitiative(card, shown));
        }

        foreach (var ally in encounter.Allies.Where(a => !a.Defeated))
        {
            Use(catalog.FindCombatant(ally.Card)?.Image);
            UsePortrait(ally.Family, true);
            UseInitiative(ally.TrackCard.StartsWith("ally:", StringComparison.Ordinal) ? ally.TrackCard["ally:".Length..] : ally.TrackCard, true);
        }

        foreach (var card in encounter.InitiativeTrack)
        {
            UseInitiative(card, true);
        }

        if (scenario?.Nodes.FirstOrDefault(n => n.Id == encounter.Node) is { } node)
        {
            var tiles = seen?.Board?.Tiles.Select(t => t.Ref).ToHashSet() ?? [];
            foreach (var tile in FogOfWar.MapsOnTable(node, encounter).SelectMany(m => m.Tiles))
            {
                Use(catalog.FindTile(tile.Ref)?.Image, tiles.Contains(tile.Ref));
            }
        }

        return used;
    }
}
