using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Games;
using Taleweaver.Api.Features.Rooms;
using Taleweaver.Api.Storage;

namespace Taleweaver.Api.Features.Gallery;

/// <summary>
/// The pictures a game uses now: its party and what they hold, the Hidden Cards revealed, the encounter on the table.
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

        void UseFigure(string family, bool shown)
        {
            Use(catalog.Packs.SelectMany(p => p.Combatants).FirstOrDefault(c => c.Family == family && c.Miniature is not null)?.Miniature, shown);
            foreach (var pack in catalog.Packs)
            {
                Use(pack.Manifest.Figures.GetValueOrDefault(family)?.Image, shown);
                Use(pack.Manifest.Portraits.GetValueOrDefault(family), shown);
            }
        }

        var campaign = state.Campaign;
        foreach (var member in campaign.Party)
        {
            var card = catalog.FindAdventurer(member.Name);
            Use(card?.Image);
            UseFigure(card?.Figure ?? member.Name.ToLowerInvariant().Replace(' ', '-'), true);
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

        foreach (var (_, image) in campaign.RevealedHiddenCards.SelectMany(catalog.HiddenCard))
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
            UseFigure(combatant.Family, shown);
            combatant.InitiativeCards.ForEach(card => UseInitiative(card, shown));
        }

        foreach (var ally in encounter.Allies.Where(a => !a.Defeated))
        {
            Use(catalog.FindCombatant(ally.Card)?.Image);
            UseFigure(ally.Family, true);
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

        string? Picture(BoardToken token)
        {
            var type = catalog.FindToken(token.Type);
            return token.Image ?? (token.Color is { } colour ? type?.Colors?.GetValueOrDefault(colour) : null) ?? type?.Image;
        }

        // A token without a square is not on the drawn map: whether the players see it is the GM's to say
        var tokens = seen?.Board?.Tokens.Select(Picture).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        foreach (var image in encounter.Tokens.Where(t => !t.Removed).Select(Picture).OfType<string>())
        {
            Use(image, tokens.Contains(image));
        }

        return used;
    }
}
