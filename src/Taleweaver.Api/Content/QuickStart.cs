using System.Text.Json.Serialization;

namespace Taleweaver.Api.Content;

/// <summary>
/// A preset of a Bounty's "Quick Start Rules" (Normal, Easy): the budget and the cards of a party made for it alone.
/// It takes the place of the budget and of the Store of <see cref="Party"/>; who may come, and the kits, stay.
/// </summary>
public sealed record QuickStart
{
    public required string Id { get; init; }

    public LocalizedText? Name { get; init; }

    public int XpPerAdventurer { get; init; }

    public int GoldPerAdventurer { get; init; }

    /// <summary>What that Gold buys; null: what the scenario sells at the departure.</summary>
    public StartItems? Items { get; init; }

    public IReadOnlyList<QuickDraw> Draws { get; init; } = [];

    /// <summary>Revealed on setting out.</summary>
    public IReadOnlyList<HiddenCardReveal> RevealHiddenCards { get; init; } = [];

    /// <summary>Disciplines an adventurer learns for free.</summary>
    public IReadOnlyList<QuickLearning> Learns { get; init; } = [];
}

/// <summary>Cards drawn at random by the party.</summary>
public sealed record QuickDraw
{
    public int Count { get; init; } = 1;

    /// <summary>The card is put on sale ("this may be purchased by any Adventurer"), not given. Unique Items only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Buy { get; init; }

    /// <summary>The decks are not shuffled together: one of them is drawn first, then a card of it (Combatant Loot cards).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OneOf { get; init; }

    public IReadOnlyList<QuickDeck> From { get; init; } = [];

    /// <summary>The line of the book.</summary>
    public LocalizedText? Text { get; init; }
}

/// <summary>Cards a <see cref="QuickDraw"/> draws from.</summary>
public sealed record QuickDeck
{
    /// <summary>unique, item, monster, or itemLoot (the Item Loot card: 2 WHITE dice give the type, the GM draws).</summary>
    public required string Deck { get; init; }

    public IReadOnlyList<string> Tiers { get; init; } = [];

    /// <summary>item: the types, all when not given.</summary>
    public IReadOnlyList<string>? Types { get; init; }

    /// <summary>monster: the families whose Monster Loot is shuffled, all when not given.</summary>
    public IReadOnlyList<string>? Families { get; init; }

    public static readonly IReadOnlySet<string> Known = new HashSet<string> { "unique", "item", "monster", "itemLoot" };
}

public sealed record QuickLearning(string Adventurer, IReadOnlyList<string> Disciplines);
