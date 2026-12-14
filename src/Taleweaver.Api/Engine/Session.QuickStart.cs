using Taleweaver.Api.Content;

namespace Taleweaver.Api.Engine;

/// <summary>
/// A Bounty played out of a campaign (its book's "Quick Start Rules"): the preset gives the budget of the preparation,
/// the cards drawn at random, the Hidden Cards revealed and the Disciplines learnt.
/// </summary>
internal sealed partial class Session
{
    private QuickStart? Preset => Options.QuickStart is { } id ? Campaign.QuickStart?.FirstOrDefault(p => p.Id == id) : null;

    /// <summary>The departure's rules: the scenario's, with the preset's budget. Its Gold counts the adventurers who come.</summary>
    private Party? PartyBlock => Preset is not { } preset
        ? Campaign.Party
        : (Campaign.Party ?? new Party()) with
        {
            StartingGold = preset.GoldPerAdventurer * Math.Max(1, State.Preparation?.Choices.Count ?? 1),
            StartingXp = preset.XpPerAdventurer,
            Start = preset.Items is { } items ? (Campaign.Party?.Start ?? new PartyStart()) with { Items = items } : Campaign.Party?.Start,
        };

    /// <summary>Drawn before anything is chosen: what is on sale is known while buying, and undo draws the same cards.</summary>
    private void DrawQuickStart(PartyPreparation preparation)
    {
        foreach (var draw in Preset?.Draws ?? [])
        {
            for (var i = 0; i < draw.Count; i++)
            {
                if (DrawQuickCard(draw, preparation) is not { } card)
                {
                    Log("quickStartNone", draw.Text);
                    break;
                }

                if (draw.Buy && card.Item is { } unique)
                {
                    if (!State.Campaign.StoreUniques.TryGetValue(PreparationStore, out var onSale))
                    {
                        State.Campaign.StoreUniques[PreparationStore] = onSale = [];
                    }

                    onSale.Add(unique);
                    Log("storeUnique", args: Args(("item", unique)));
                }
                else
                {
                    preparation.Drawn.Add(card);
                    Log(card.Item is null ? "quickStartItemLoot" : "quickStartDrawn", args: Args(("item", card.Item), ("tier", card.Tiers?.FirstOrDefault())));
                }
            }
        }
    }

    private DrawnCard? DrawQuickCard(QuickDraw draw, PartyPreparation preparation)
    {
        var decks = draw.From.Select(deck => QuickCards(deck, preparation)).Where(cards => cards.Count > 0).ToList();
        if (decks.Count == 0)
        {
            return null;
        }

        var cards = draw.OneOf ? decks[NextRandom(decks.Count)] : decks.SelectMany(d => d).Distinct().ToList();
        return cards[NextRandom(cards.Count)];
    }

    private List<DrawnCard> QuickCards(QuickDeck deck, PartyPreparation preparation)
    {
        if (deck.Deck == "itemLoot")
        {
            return [new DrawnCard(null, deck.Tiers)];
        }

        var packs = Campaign.Packs;
        var ids = deck.Deck switch
        {
            "unique" => deck.Tiers.SelectMany(UniquesLeft),
            "monster" => Catalog.Combatants
                .Where(c => packs.Contains(c.Id.Split(':')[0]) && (deck.Families is not { } families || families.Contains(c.Family)))
                .SelectMany(c => c.MonsterLoot),
            _ => Catalog.Packs.SelectMany(p => p.Items)
                .Where(i => i is { Unique: false, Story: false } && packs.Contains(i.Id.Split(':')[0]) && i.Tier is { } tier && deck.Tiers.Contains(tier)
                            && (deck.Types is not { } types || types.Contains(i.Type)))
                .Select(i => i.Id),
        };
        return ids.Distinct().Where(id => preparation.Drawn.All(d => d.Item != id)).Select(id => new DrawnCard(id)).ToList();
    }

    private void LearnAtQuickStart(AdventurerState member)
    {
        foreach (var id in Preset?.Learns.Where(l => Catalog.FindAdventurer(member.Name) is { } card && PartyRules.Matches(card, l.Adventurer))
                     .SelectMany(l => l.Disciplines) ?? [])
        {
            if (member.Disciplines.All(d => d.Id != id))
            {
                member.Disciplines.Add(new LearnedDiscipline { Id = id });
            }
        }
    }

    /// <summary>On setting out: the cards drawn wait to be handed out, as any loot.</summary>
    private void GainQuickStart(PartyPreparation preparation)
    {
        if (Preset is not { } preset)
        {
            return;
        }

        // The Unique Item nobody bought goes back with the others: the Store it was in is gone
        if (Campaign.Store is null)
        {
            State.Campaign.StoreUniques.Remove(PreparationStore);
        }

        foreach (var card in preparation.Drawn)
        {
            State.Campaign.Items.Add(card.Item ?? $"1 {card.Tiers?.FirstOrDefault()} item (Item Loot)");
            GainOwned(card.Item, card.Item is null ? "itemLoot" : "quickStart", card.Tiers);
        }

        foreach (var card in preset.RevealHiddenCards)
        {
            RevealHiddenCard(card.Size, card.Code);
        }
    }
}
