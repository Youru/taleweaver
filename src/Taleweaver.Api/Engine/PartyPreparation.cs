using Taleweaver.Api.Common;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Engine;

/// <summary>
/// The party being made before the departure (roadmap §5.2). Only <see cref="Choices"/> and <see cref="HiddenShown"/>
/// are chosen; the rest is what the scenario's rules give, kept here so that the GM and the phones read one answer.
/// </summary>
public sealed class PartyPreparation
{
    public List<PartyChoice> Choices { get; set; } = [];

    /// <summary>The GM offers the adventurers still to unlock (spoilers).</summary>
    public bool HiddenShown { get; set; }

    public int Min { get; set; }

    public int Max { get; set; }

    /// <summary>Gold of the party before buying, and what is left of it.</summary>
    public int Gold { get; set; }

    public int GoldLeft { get; set; }

    public int Xp { get; set; }

    public bool Custom { get; set; }

    public List<AdventurerOffer> Adventurers { get; set; } = [];

    public List<StarterKit> Kits { get; set; } = [];

    public bool ItemsOpen { get; set; }

    public List<ItemOffer> Items { get; set; } = [];

    public int? MaxItems { get; set; }

    /// <summary>Catalogue ids of the Disciplines that may be bought.</summary>
    public List<string> Disciplines { get; set; } = [];

    public int? MaxDisciplines { get; set; }

    /// <summary>Quick Start: the cards drawn for free, handed out by the GM once the party has set out.</summary>
    public List<DrawnCard> Drawn { get; set; } = [];

    /// <summary>A game started midway (midway-start-spec): the sheet is copied, no budget applies.</summary>
    public bool Midway { get; set; }

    /// <summary>Midway: the step the party enters on setting out.</summary>
    public string? EntryNode { get; set; }

    /// <summary>Midway: the encounter played before the entry, as "lastEncounter" reads it.</summary>
    public string? LastEncounter { get; set; }

    /// <summary>Midway: the scenario of the file imported; null for a sheet copied from paper.</summary>
    public string? ImportedFrom { get; set; }

    /// <summary>Midway: the steps a game imported went through, in order; empty for a sheet copied from paper.</summary>
    public List<string> Path { get; set; } = [];

    /// <summary>Midway: what the imported file held and this game does not know (catalogue ids, names): left out.</summary>
    public List<string> LeftOut { get; set; } = [];

    /// <summary>Midway: what the GM is told without being stopped (<see cref="MidwayCodes"/>).</summary>
    public List<string> Notices { get; set; } = [];

    /// <summary>Error code of what still prevents the departure; null: the GM may set out.</summary>
    public string? Missing { get; set; }

    /// <summary>
    /// What the phones read. Midway, the step, the path and the adventurers still to unlock stay with the GM: the latter
    /// are offered to copy a sheet, nobody asked to show them.
    /// </summary>
    public PartyPreparation ForPhones() => !Midway ? this : new PartyPreparation
    {
        Midway = true,
        Choices = Choices,
        Min = Min,
        Max = Max,
        Custom = Custom,
        Adventurers = Adventurers.Where(a => !a.Hidden || Choices.Exists(c => c.Adventurer == a.Name)).ToList(),
    };
}

/// <summary>One adventurer's choices: a kit, and what is bought.</summary>
public sealed record PartyChoice
{
    public required string Adventurer { get; init; }

    public string? Kit { get; init; }

    /// <summary>Null: as before; empty: nothing.</summary>
    [KeptWhenEmpty]
    public IReadOnlyList<string>? Items { get; init; }

    [KeptWhenEmpty]
    public IReadOnlyList<string>? Disciplines { get; init; }
}

public sealed record AdventurerOffer(string Name, string Id, string? Image, bool Hidden, bool Required);

/// <param name="Unique">A Unique Item drawn for the Store (limit 1).</param>
public sealed record ItemOffer(string Item, int Price, bool Unique = false);

/// <summary>A card of the Quick Start: an item, or one the GM still has to draw within these tiers (Item Loot).</summary>
public sealed record DrawnCard(string? Item, IReadOnlyList<string>? Tiers = null);
