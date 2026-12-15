namespace Taleweaver.Api.Content;

/// <summary>
/// Read-only queries over the enabled packs. Built from what <see cref="Storage.IContentStore"/> returns,
/// so it does not depend on how the content is stored.
/// </summary>
public sealed class Catalog
{
    private readonly Dictionary<string, Combatant> _combatants;
    private readonly ILookup<string, Combatant> _families;
    private readonly HashSet<string> _ids;

    public Catalog(IEnumerable<Pack> packs)
    {
        Packs = packs.ToList();

        // Packs come dependencies first: a later pack replaces a card only when its manifest says so
        // (overrides: corrected "1.2" cards keep their original id)
        _combatants = [];
        foreach (var pack in Packs)
        {
            foreach (var combatant in pack.Combatants)
            {
                if (!_combatants.ContainsKey(combatant.Id) || pack.Manifest.Overrides.Contains(combatant.Id))
                {
                    _combatants[combatant.Id] = combatant;
                }
            }
        }

        _families = _combatants.Values.ToLookup(c => c.Family);
        _ids = Packs.SelectMany(AllIds).ToHashSet();
    }

    public IReadOnlyList<Pack> Packs { get; }

    public IEnumerable<Combatant> Combatants => _combatants.Values;

    /// <summary>Is this id ("um1:item/cave-sickle"…) defined by one of the packs?</summary>
    public bool Contains(string id) => _ids.Contains(id);

    public Combatant? FindCombatant(string id) => _combatants.GetValueOrDefault(id);

    /// <summary>Squares on a side of this figure's base: 2 for "2x2", else 1. The figure it is played with first, then its family.</summary>
    public int BaseSide(string? figure, string family) =>
        (BaseOf(figure) ?? BaseOf(family)) == "2x2" ? 2 : 1;

    private string? BaseOf(string? name) =>
        name is null
            ? null
            : _families[name].Select(c => c.BaseSize).FirstOrDefault(s => s is not null)
              ?? Packs.Select(p => p.Manifest.Figures.GetValueOrDefault(name)?.BaseSize).FirstOrDefault(s => s is not null);

    /// <summary>The item card of this id (the last pack's, when several define it).</summary>
    public ItemUpgrade? FindUpgrade(string? id) => id is null ? null : Packs.SelectMany(p => p.ItemUpgrades).LastOrDefault(u => u.Id == id);

    public Discipline? FindDiscipline(string? id) => id is null ? null : Packs.SelectMany(p => p.Disciplines).LastOrDefault(d => d.Id == id);

    /// <summary>The Adventurer Card of a party member, by id or by name ("Rook", "rook"); the last pack's wins.</summary>
    public Adventurer? FindAdventurer(string? nameOrId) =>
        nameOrId is null
            ? null
            : Packs.SelectMany(p => p.Adventurers).LastOrDefault(a =>
                a.Id == nameOrId
                || a.Name.Values.Any(n => string.Equals(n, nameOrId, StringComparison.OrdinalIgnoreCase))
                || a.Id.EndsWith("/" + nameOrId, StringComparison.OrdinalIgnoreCase));

    public Item? FindItem(string? id) => id is null ? null : Packs.SelectMany(p => p.Items).LastOrDefault(i => i.Id == id);

    public Tile? FindTile(string? id) => id is null ? null : Packs.SelectMany(p => p.Tiles).LastOrDefault(t => t.Id == id);

    /// <summary>No Scaling (p. 88): the family's lowest Loot LVL card, whatever the encounter's.</summary>
    public Combatant? LowestCardFor(string family, IReadOnlySet<string>? packs = null) =>
        IntelligentCards(family, packs)
            .OrderBy(c => LootLevels.IsKnown(c.LootLevel) ? LootLevels.Rank(c.LootLevel) : int.MaxValue)
            .ThenBy(c => FirstActivation(c.Activation))
            .FirstOrDefault();

    /// <summary>The cards behind a Hidden Card's code ("large:BP1"), as the packs map them.</summary>
    public IReadOnlyList<(LocalizedText Name, string Image)> HiddenCard(string key)
    {
        var cards = new List<(LocalizedText, string)>();
        foreach (var id in HiddenCardValues(key))
        {
            if (id.StartsWith("assets/", StringComparison.Ordinal))
            {
                // A card of no catalogue: only its picture, named by its code
                cards.Add((new Dictionary<string, string> { ["en"] = key[(key.IndexOf(':') + 1)..] }, id));
            }
            else if (FindDiscipline(id) is { Image: { } face } discipline)
            {
                cards.Add((discipline.Name, face));
            }
            else if (FindCombatant(id) is { Image: { } board } combatant)
            {
                cards.Add((combatant.Name, board));
            }
            else if (FindItem(id) is { Image: { } picture } item)
            {
                cards.Add((item.Name, picture));
            }
            else if (Packs.SelectMany(p => p.InitiativeCards).LastOrDefault(c => c.Id == id) is { Image: { } track } initiative)
            {
                cards.Add((new Dictionary<string, string> { ["en"] = initiative.Label }, track));
            }
        }

        return cards;
    }

    /// <summary>What a code reveals: catalogue ids, or pictures ("assets/…") of cards of no catalogue.</summary>
    public IEnumerable<string> HiddenCardValues(string key) =>
        Packs.SelectMany(p => p.Manifest.HiddenCards.TryGetValue(key, out var ids) ? ids : []);

    public TokenType? FindToken(string? id) => id is null ? null : Packs.SelectMany(p => p.Tokens).LastOrDefault(t => t.Id == id);

    /// <summary>The Intelligent cards of a family (empty when the family is unknown).</summary>
    public IReadOnlyList<Combatant> IntelligentCards(string family) =>
        _families[family].Where(c => c.Kind == "intelligent").ToList();

    /// <summary>
    /// The family's Intelligent cards of these packs; when none of them has the family, every pack's
    /// (the checker then warns that another pack is used). Null: every pack.
    /// </summary>
    public IReadOnlyList<Combatant> IntelligentCards(string family, IReadOnlySet<string>? packs)
    {
        var all = IntelligentCards(family);
        if (packs is null)
        {
            return all;
        }

        var own = all.Where(c => InPacks(c, packs)).ToList();
        return own.Count > 0 ? own : all;
    }

    /// <summary>Is this card of one of these packs (null: of any)?</summary>
    public static bool InPacks(Combatant card, IReadOnlySet<string>? packs) =>
        packs is null || (ContentId.Parse(card.Id).Pack is { } pack && packs.Contains(pack));

    /// <summary>
    /// The packs a scenario plays with: those it declares, the packs they depend on, and homebrew.
    /// Null when it declares none (every enabled pack).
    /// </summary>
    public IReadOnlySet<string>? ScenarioPacks(IReadOnlyCollection<string> declared)
    {
        if (declared.Count == 0)
        {
            return null;
        }

        var byId = Packs.ToDictionary(p => p.Id);
        var packs = new HashSet<string> { Scenario.HomebrewPack };
        var pending = new Stack<string>(declared);
        while (pending.TryPop(out var id))
        {
            if (packs.Add(id) && byId.TryGetValue(id, out var pack))
            {
                foreach (var dependency in pack.Manifest.DependsOn)
                {
                    pending.Push(dependency);
                }
            }
        }

        return packs;
    }

    /// <summary>
    /// Rulebook p. 79: the card of the family with the highest loot level that does not exceed the
    /// encounter's. A card with loot level "any" (or none) always qualifies, at the lowest priority.
    /// </summary>
    /// <param name="packs">The scenario's packs (<see cref="ScenarioPacks"/>): their cards first.</param>
    public Combatant? CardFor(string family, string? lootLevel, IReadOnlySet<string>? packs = null)
    {
        if (packs is not null && Best(lootLevel, IntelligentCards(family).Where(c => InPacks(c, packs))) is { } own)
        {
            return own;
        }

        return Best(lootLevel, IntelligentCards(family));
    }

    private static Combatant? Best(string? lootLevel, IEnumerable<Combatant> cards)
    {
        var encounterRank = LootLevels.Rank(lootLevel);
        return cards
            .Where(c => c.LootLevel is null or LootLevels.Any
                        || (LootLevels.IsKnown(c.LootLevel) && encounterRank >= 0 && LootLevels.Rank(c.LootLevel) <= encounterRank))
            .OrderByDescending(c => LootLevels.Rank(c.LootLevel))
            .ThenBy(c => FirstActivation(c.Activation))
            .FirstOrDefault();
    }

    /// <summary>The first activation number printed ("1-3" → 1, "7-9" → 7): the first group comes first.</summary>
    private static int FirstActivation(string? activation) =>
        activation is not null && int.TryParse(new string(activation.TrimStart().TakeWhile(char.IsDigit).ToArray()), out var first) ? first : int.MaxValue;

    private static IEnumerable<string> AllIds(Pack pack) =>
        pack.Combatants.Select(c => c.Id)
            .Concat(pack.Items.Select(i => i.Id))
            .Concat(pack.ItemUpgrades.Select(u => u.Id))
            .Concat(pack.Disciplines.Select(d => d.Id))
            .Concat(pack.Adventurers.Select(a => a.Id))
            .Concat(pack.Tiles.Select(t => t.Id))
            .Concat(pack.Tokens.Select(t => t.Id))
            .Concat(pack.InitiativeCards.Select(i => i.Id));
}
