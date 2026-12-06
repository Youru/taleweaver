using System.Text.Json;

namespace Taleweaver.Api.Content;

public sealed record Item
{
    public required string Id { get; init; }

    public required LocalizedText Name { get; init; }

    /// <summary>mundane, common, uncommon, rare, story, wandering, monster, or null.</summary>
    public string? Tier { get; init; }

    public required string Type { get; init; }

    public bool Unique { get; init; }

    public bool Story { get; init; }

    /// <summary>Family whose monster loot this item is.</summary>
    public string? MonsterOf { get; init; }

    public int? Cost { get; init; }

    public int? Copies { get; init; }

    public string? Rarity { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public LocalizedText? Text { get; init; }

    /// <summary>The icons printed on the front (dice, hands, range, Armor, Defense…); null when it prints none.</summary>
    public ItemStats? Stats { get; init; }

    public ItemSide? BackSide { get; init; }

    /// <summary>The symbol abilities of the band at the bottom of the card (reference/act1/item-cards/symbols.json).</summary>
    public IReadOnlyList<SymbolAbility>? SymbolAbilities { get; init; }

    public string? Image { get; init; }

    public string? ImageBack { get; init; }

    public string? Review { get; init; }

    /// <summary>A Companion has its own space, one each, and is never Stored in the Pack (rulebook p. 71).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsCompanion => Type == CompanionType || Tags.Contains("COMPANION");

    public const string CompanionType = "companion";

    /// <summary>A reward's type, compound as the books print it: "armor/core" is an Armor or a Core.</summary>
    public static string[] TypesOf(string type) => type.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public sealed record ItemSide(LocalizedText Name, IReadOnlyList<string> Tags, LocalizedText Text)
{
    public ItemStats? Stats { get; init; }

    public IReadOnlyList<SymbolAbility>? SymbolAbilities { get; init; }
}

/// <summary>
/// The icons of an item card (rulebook p. 30 and 89): a weapon's combat dice, hands and Melee/Ranged icon,
/// and the bonuses to the Armor, Defense, Health and Movement of who equips it.
/// </summary>
public sealed record ItemStats
{
    /// <summary>Combat dice by colour; a black die is always rolled (Empowered).</summary>
    public IReadOnlyList<string>? Dice { get; init; }

    public int? Hands { get; init; }

    /// <summary>melee, ranged, or either (the Melee/Ranged icon: it takes the other weapon's).</summary>
    public string? Attack { get; init; }

    /// <summary>The Ranged icon's value.</summary>
    public int? Range { get; init; }

    public int? Armor { get; init; }

    /// <summary>A number, or "X" when the card's text sets it.</summary>
    public JsonElement? Defense { get; init; }

    public int? Health { get; init; }

    public int? Movement { get; init; }
}

public sealed record ItemUpgrade
{
    public required string Id { get; init; }

    public required LocalizedText Name { get; init; }

    public int? Cost { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public LocalizedText? Text { get; init; }

    /// <summary>The Health icon: added to the maximum HP of who has the upgraded item equipped.</summary>
    public int? Health { get; init; }

    public string? Image { get; init; }
}

/// <summary>A Discipline card (rulebook p. 24, 33): its tree and level; a Story Discipline has no level and is never bought with XP.</summary>
public sealed record Discipline
{
    public required string Id { get; init; }

    public required LocalizedText Name { get; init; }

    /// <summary>
    /// assemblage, cruor, martial, sanctus, subterfuge, story; and two kinds of card of the same format (rulebook p. 76):
    /// familiar (chosen once with the Familiar Discipline), exalted (an Exalted Esper, used with Exalted Summoning).
    /// </summary>
    public required string Tree { get; init; }

    public int? Level { get; init; }

    public bool Story { get; init; }

    /// <summary>XP cost printed on the card, when known.</summary>
    public int? Cost { get; init; }

    /// <summary>The passive Health icon: added to the maximum HP (may be negative).</summary>
    public int? Health { get; init; }

    /// <summary>"+X Health, X equal to your highest LVL Discipline" of this tree.</summary>
    public string? HealthPerHighestLevel { get; init; }

    /// <summary>The passive Movement icon (Tatva).</summary>
    public int? Movement { get; init; }

    public const string FamiliarTree = "familiar";

    public const string ExaltedTree = "exalted";

    public string? Image { get; init; }
}

/// <summary>
/// An Adventurer Card (rulebook p. 25): base Health, Defense and Movement, the Stamina Recovery Bar (SP gained
/// each turn, and the most SP the adventurer may hold), the five Skills and the base dice.
/// </summary>
public sealed record Adventurer
{
    public required string Id { get; init; }

    /// <summary>The first name, as the party knows the adventurer ("Rook").</summary>
    public required LocalizedText Name { get; init; }

    public LocalizedText? FullName { get; init; }

    public int Health { get; init; } = 12;

    public int Defense { get; init; } = 7;

    public int Movement { get; init; } = 6;

    public AdventurerStamina Stamina { get; init; } = new(3, 5);

    /// <summary>presence, lore, agility, perception, strength.</summary>
    public IReadOnlyDictionary<string, int> Skills { get; init; } = new Dictionary<string, int>();

    public IReadOnlyList<string> Conviction { get; init; } = [];

    public IReadOnlyList<string> Casting { get; init; } = [];

    public AdventurerAbility? Ability { get; init; }

    /// <summary>Still to unlock in the story (a spoiler): offered only when the scenario names them or the GM shows them.</summary>
    public bool Hidden { get; init; }

    /// <summary>Figure key in the pack ("rook").</summary>
    public string? Figure { get; init; }

    public string? Image { get; init; }

    public string? ImageBack { get; init; }
}

/// <summary>The Stamina Recovery Bar: red dots (SP gained each turn), all dots (the most SP held).</summary>
public sealed record AdventurerStamina(int Recovery, int Max);

public sealed record AdventurerAbility(LocalizedText Name);

/// <summary>A map tile side. Tiles are 6×6 squares, unless <see cref="Size"/> says otherwise (the Sheets of an Adventure Pack).</summary>
public sealed record Tile
{
    /// <summary>Width and height of a tile without a <see cref="Size"/>, in squares.</summary>
    public const int SquaresPerSide = 6;

    /// <summary>Width of the side, tile not rotated, in squares.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int Width => Size?.W ?? SquaresPerSide;

    /// <summary>Height of the side, tile not rotated, in squares.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int Height => Size?.H ?? SquaresPerSide;

    /// <summary>
    /// The rectangle a laid tile covers on the board: its X, Y are the top-left corner of the turned
    /// footprint, which swaps width and height on a quarter turn. A tile missing from the catalog is 6×6.
    /// </summary>
    public static Rect Footprint(MapTile laid, Tile? tile)
    {
        var (w, h) = (tile?.Width ?? SquaresPerSide, tile?.Height ?? SquaresPerSide);
        return QuarterTurns(laid.Rotation ?? 0) % 2 == 1 ? new Rect(laid.X, laid.Y, h, w) : new Rect(laid.X, laid.Y, w, h);
    }

    /// <summary>Whether a laid tile covers a square.</summary>
    public static bool Covers(MapTile laid, Tile? tile, Cell square)
    {
        var r = Footprint(laid, tile);
        return square.X >= r.X && square.X < r.X + r.W && square.Y >= r.Y && square.Y < r.Y + r.H;
    }

    private static int QuarterTurns(int rotation) => (((rotation / 90) % 4) + 4) % 4;

    public required string Id { get; init; }

    public required string Name { get; init; }

    public string? PairedSide { get; init; }

    public TileSize? Size { get; init; }

    /// <summary>The scenery of this side (forest, crypt…): tiles of one encounter should match.</summary>
    public string? Theme { get; init; }

    public string? Image { get; init; }

    /// <summary>
    /// The terrain printed on this side, tile not rotated: 6 rows (top to bottom) of 6 squares (left to
    /// right). <c>.</c> normal, <c>h</c> hindering, <c>w</c> water, <c>m</c> muck, <c>o</c> obstructing,
    /// <c>d</c> dangerous, <c>s</c> special. Empty when not surveyed.
    /// </summary>
    public IReadOnlyList<string> Terrain { get; init; } = [];

    /// <summary>The Elevation of each square, as <see cref="Terrain"/> (digits); empty when the side is flat.</summary>
    public IReadOnlyList<string> Elevation { get; init; } = [];

    /// <summary>
    /// The colour of each square, measured on the image, as <see cref="Terrain"/>: <c>g</c> green,
    /// <c>y</c> gold, ochre or brown, <c>b</c> blue, <c>r</c> red, <c>k</c> grey or dark.
    /// </summary>
    public IReadOnlyList<string> Palette { get; init; } = [];

    /// <summary>The colour of each square once laid on the board, rotated as the tile; nothing while the rotation is unknown.</summary>
    public IEnumerable<(Cell Cell, char Colour)> LaidPalette(MapTile laid)
    {
        if (laid.Rotation is not { } rotation)
        {
            yield break;
        }

        for (var y = 0; y < Palette.Count && y < Height; y++)
        {
            for (var x = 0; x < Palette[y].Length && x < Width; x++)
            {
                var (dx, dy) = Rotate(x, y, rotation, Width, Height);
                yield return (new Cell(laid.X + dx, laid.Y + dy), Palette[y][x]);
            }
        }
    }

    private static readonly Dictionary<char, string> TerrainKinds = new()
    {
        ['h'] = "hindering",
        ['w'] = "water",
        ['m'] = "muck",
        ['o'] = "obstructing",
        ['d'] = "dangerous",
        ['s'] = "special",
    };

    /// <summary>
    /// The printed terrain of this side once laid on the board, rotated clockwise as the tile; nothing
    /// while the rotation is unknown.
    /// </summary>
    public IEnumerable<(Cell Cell, string Kind)> PrintedTerrain(MapTile laid)
    {
        if (laid.Rotation is not { } rotation)
        {
            yield break;
        }

        for (var y = 0; y < Terrain.Count && y < Height; y++)
        {
            for (var x = 0; x < Terrain[y].Length && x < Width; x++)
            {
                if (TerrainKinds.TryGetValue(Terrain[y][x], out var kind))
                {
                    var (dx, dy) = Rotate(x, y, rotation, Width, Height);
                    yield return (new Cell(laid.X + dx, laid.Y + dy), kind);
                }
            }
        }
    }

    /// <summary>
    /// Where a square of a <paramref name="width"/>×<paramref name="height"/> side lands, from the top-left
    /// corner of the turned footprint, once the tile is turned clockwise by <paramref name="rotation"/> degrees.
    /// </summary>
    public static (int X, int Y) Rotate(int x, int y, int rotation, int width = SquaresPerSide, int height = SquaresPerSide)
    {
        return QuarterTurns(rotation) switch
        {
            1 => (height - 1 - y, x),
            2 => (width - 1 - x, height - 1 - y),
            3 => (y, width - 1 - x),
            _ => (x, y),
        };
    }
}

public sealed record TileSize(int W, int H);

/// <summary>A custom die (by colour, "white", "black"…): its six faces.</summary>
public sealed record Die
{
    public required string Id { get; init; }

    public required LocalizedText Name { get; init; }

    public string? Image { get; init; }

    public IReadOnlyList<DieFace> Faces { get; init; } = [];
}

/// <summary>One face: the number rolled and the symbols it shows. The black die only shows symbols, or the skull.</summary>
public sealed record DieFace(int Value, int Shield = 0, int Book = 0, int Star = 0, bool Skull = false);

public sealed record TokenType
{
    public required string Id { get; init; }

    public required LocalizedText Name { get; init; }

    public required string Category { get; init; }

    public string? Size { get; init; }

    public string? Image { get; init; }

    public string? ImageBack { get; init; }

    /// <summary>Coloured variants (objectives, exits, loot…): colour → image.</summary>
    public IReadOnlyDictionary<string, string>? Colors { get; init; }

    /// <summary>Other pictures of the same token (another print, another sheet): a map token may pick one (<see cref="MapToken.Image"/>).</summary>
    public IReadOnlyList<string> ImageVariants { get; init; } = [];

    /// <summary>
    /// The effect a figure has when this token stands in its place on the board ("burrowed": a Burrowed figure is
    /// replaced by the Burrow token): a setup figure that starts with it is drawn as this token.
    /// </summary>
    public string? FigureEffect { get; init; }

    public string? Terrain { get; init; }

    public bool? BlocksLineOfSight { get; init; }

    public string? Effect { get; init; }

    public string? Ability { get; init; }

    public string? Variant { get; init; }
}

public sealed record InitiativeCard
{
    public required string Id { get; init; }

    public required string Label { get; init; }

    public bool Adventurer { get; init; }

    /// <summary>Activation range printed on the card ([1, 3], [4, 6]), or null.</summary>
    public IReadOnlyList<int>? Group { get; init; }

    public string? Family { get; init; }

    public bool Hidden { get; init; }

    public string? Border { get; init; }

    public bool Lowres { get; init; }

    public string? Image { get; init; }
}

/// <summary>rules.json: game vocabulary (effects, tags, terrains, loot decks…).</summary>
public sealed record PackRules
{
    public IReadOnlyList<RuleEntry> Effects { get; init; } = [];

    public IReadOnlyList<RuleEntry> AbilityTokens { get; init; } = [];

    public IReadOnlyList<RuleEntry> TerrainTypes { get; init; } = [];

    public IReadOnlyList<RuleEntry> Tags { get; init; } = [];

    public IReadOnlyList<RuleEntry> CombatantTokens { get; init; } = [];

    public IReadOnlyList<LootDeck> LootDecks { get; init; } = [];

    public JsonElement? Currents { get; init; }
}

public sealed record RuleEntry
{
    public required string Id { get; init; }

    public required LocalizedText Name { get; init; }

    public LocalizedText? Text { get; init; }

    public string? Polarity { get; init; }

    public string? Condition { get; init; }

    public string? Kind { get; init; }

    public bool? Discard { get; init; }

    public int? Limit { get; init; }
}

public sealed record LootDeck
{
    public required string LootLevel { get; init; }

    public IReadOnlyList<LootCard> Cards { get; init; } = [];

    public int? SellPrice { get; init; }

    public int? UniqueSellPrice { get; init; }

    public int? UpgradeCost { get; init; }
}

public sealed record LootCard(string Kind, int? Value, int Count);
