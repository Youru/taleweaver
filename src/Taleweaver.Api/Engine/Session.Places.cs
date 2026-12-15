using System.Text.Json;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Engine;

/// <summary>
/// Where the figures stand, when the GM follows the moves on the table: ending a turn on a token or a tile, entering a
/// Terrain, a figure moved by the scenario (data model §3.6, §3.7.2). Nothing is known of a figure never placed.
/// </summary>
internal sealed partial class Session
{
    private const string EndTurnOnMode = "endTurnOn";
    private const string EnterMode = "enter";

    /// <summary>The live tokens lying on a square.</summary>
    private IEnumerable<BoardToken> TokensAt(Cell square) =>
        Encounter.Tokens.Where(t => !t.Removed && t.Area is { } area && area.Cells().Contains(square));

    /// <summary>The tiles on the table under a square ("um1:tile/um5").</summary>
    private IEnumerable<string> TilesAt(Cell square) =>
        FogOfWar.MapsOnTable(EncounterNode, Encounter).SelectMany(m => m.Tiles)
            .Where(t => Tile.Covers(t, Catalog.FindTile(t.Ref), square))
            .Select(t => t.Ref);

    /// <summary>What the tile prints on a square, whatever Terrain token lies on it.</summary>
    private string? PrintedTerrainAt(Cell square) =>
        FogOfWar.MapsOnTable(EncounterNode, Encounter).SelectMany(m => m.Tiles).Reverse()
            .SelectMany(laid => Catalog.FindTile(laid.Ref)?.PrintedTerrain(laid) ?? [])
            .Where(t => t.Cell == square)
            .Select(t => t.Kind)
            .FirstOrDefault();

    /// <summary>
    /// A turnEnd trigger with a place (token, tile): the figure must end there. Without instance or family, only an
    /// Adventurer counts ("an Adventurer ends their turn on…").
    /// </summary>
    private bool EndsOn(EventTrigger trigger, string figure)
    {
        if (trigger.Token is not { Count: > 0 } && trigger.Tile is not { Count: > 0 })
        {
            return true;
        }

        if ((trigger.Instance is null && trigger.Family is null && !IsAdventurer(figure)) || SquareOf(figure) is not { } at)
        {
            return false;
        }

        return (trigger.Token is not { Count: > 0 } keys || TokensAt(at).Any(t => keys.Contains(t.Key)))
               && (trigger.Tile is not { Count: > 0 } tiles || TilesAt(at).Any(tiles.Contains));
    }

    /// <summary>Tokens activated by ending a turn on them ("endTurnOn"): an Exit, as its rule says.</summary>
    private void ActivateTokensEndedOn(string figure)
    {
        if (!IsAdventurer(figure) || SquareOf(figure) is not { } at)
        {
            return;
        }

        foreach (var key in TokensAt(at).Select(t => t.Key).Distinct().Where(k => ModesOf(k).Contains(EndTurnOnMode)).ToList())
        {
            ActivateToken(key, EndTurnOnMode);
        }
    }

    /// <summary>
    /// An Adventurer moved by the GM: tokens activated by moving onto them ("enter", once each), Terrain entered
    /// (enterTerrain). Fired while a question waits: their actions come after it.
    /// </summary>
    private void Moved(string figure, Cell? from, Cell to)
    {
        if (!IsAdventurer(figure) || from == to)
        {
            return;
        }

        var waiting = State.Prompt is not null ? State.PendingActions.ToList() : null;
        if (waiting is not null)
        {
            State.PendingActions.Clear();
        }

        var author = _author;
        _author = AuthorOf(figure);
        foreach (var key in TokensAt(to).Select(t => t.Key).Distinct()
                     .Where(k => ModesOf(k).Contains(EnterMode) && !Encounter.ActivatedTokens.Contains(k)).ToList())
        {
            ActivateToken(key, EnterMode);
        }

        var tiles = TilesAt(to).ToList();
        Fire(e => e.Trigger.On == "enterTerrain" && Enters(e.Trigger, from, to, tiles));
        _author = author;
        if (waiting is not null)
        {
            State.PendingActions.AddRange(waiting);
        }
    }

    private bool Enters(EventTrigger trigger, Cell? from, Cell to, IReadOnlyList<string> tiles)
    {
        var terrain = trigger.Terrain ?? "water";
        string? TerrainOf(Cell square) => trigger.Printed == true ? PrintedTerrainAt(square) : TerrainAt(square);
        return TerrainOf(to) == terrain
               && (from is not { } before || TerrainOf(before) != terrain)
               && (trigger.Tile is not { Count: > 0 } wanted || tiles.Any(wanted.Contains));
    }

    // ---- moveFigure ----

    /// <summary>
    /// Figures moved by the scenario ("move the Fragors to…", "place your figure on the Blue Objective"): on a square
    /// ({x, y}, {on: "token:…"}) or in a zone ({zone}). A square taken, or a place unknown: the GM is told, with the text.
    /// </summary>
    private void MoveFigures(ScenarioAction action)
    {
        var figures = FiguresToMove(action);
        var squares = PlacesFor(action.At);
        foreach (var figure in figures)
        {
            var taken = OccupiedSquares(except: figure).ToHashSet();
            var side = Find(figure) is { } moved ? BaseSideOf(moved) : 1;
            if (squares.Where(s => !new Rect(s.X, s.Y, side, side).Cells().Any(taken.Contains)).Select(s => (Cell?)s).FirstOrDefault() is { } free)
            {
                SetPosition(figure, free);
                Log("figureMoved", action.Text, Args(("figure", figure), ("at", free.ToString())));
            }
            else
            {
                Log("figureMoveManual", action.Text, Args(("figure", figure), ("at", Json(action.At))));
            }
        }
    }

    /// <summary>The figures named: an instance, the living members of a family, or an Adventurer ("who").</summary>
    private List<string> FiguresToMove(ScenarioAction action)
    {
        if (action.Instance is { } instance)
        {
            return Find(instance) is { Defeated: false } ? [instance] : [];
        }

        if (action.Family is { } family)
        {
            return Alive().Where(c => IsOfFamily(c, family)).Select(c => c.Instance).ToList();
        }

        return MemberOf(WhoIs(action) ?? _author) is { Defeated: false } member
               && Encounter.Adventurers.Any(a => a.Name == member.Name)
            ? [AdventurerCard + member.Name]
            : [];
    }

    /// <summary>The squares a move aims at, in order: one square, or a zone row by row.</summary>
    private List<Cell> PlacesFor(JsonElement? at)
    {
        if (at is { ValueKind: JsonValueKind.Object } where && where.TryGetProperty("zone", out var zone) && zone.GetString() is { } id)
        {
            return FogOfWar.MapsOnTable(EncounterNode, Encounter).SelectMany(m => m.Zones)
                .Where(z => z.Id == id).SelectMany(z => RowByRow(z.Rect)).Distinct().ToList();
        }

        return Locate(at) is { } square ? [square] : [];
    }

    /// <summary>Every square a figure stands on, a 2×2 base's four included.</summary>
    /// <param name="except">This figure's own squares are left out.</param>
    private IEnumerable<Cell> OccupiedSquares(string? except = null) =>
        Encounter.Adventurers.Where(a => !a.Defeated && AdventurerCard + a.Name != except).Select(a => (a.Position, Side: 1))
            .Concat(Encounter.Allies.Select(a => (a.Position, Side: Catalog.BaseSide(a.Figure, a.Family))))
            .Concat(Alive().Where(c => c.Instance != except).Select(c => (c.Position, Side: BaseSideOf(c))))
            .SelectMany(f => f.Position is { } at ? new Rect(at.X, at.Y, f.Side, f.Side).Cells() : []);

    private int BaseSideOf(CombatantState figure) => Catalog.BaseSide(figure.Figure, figure.Family);

    /// <summary>
    /// Figures that change size (rulebook p. 82): an Alternate larger or smaller than the figure it replaces occupies at
    /// least one of the squares meant for it, else the nearest free ones. Without a square known, the GM is told the rule.
    /// </summary>
    private void FitPossibleSpawn(CombatantState figure, string family)
    {
        var side = BaseSideOf(figure);
        var meant = Catalog.BaseSide(null, family);
        if (figure.Family == family || side == meant)
        {
            return;
        }

        if (figure.Position is { } at)
        {
            var wanted = new Rect(at.X, at.Y, meant, meant).Cells().ToList();
            var taken = OccupiedSquares(except: figure.Instance).ToHashSet();
            var free = FogOfWar.MapsOnTable(EncounterNode, Encounter).SelectMany(m => m.Tiles)
                .SelectMany(t => Tile.Footprint(t, Catalog.FindTile(t.Ref)).Cells()).Concat(OnTerrainTokens())
                .Where(s => !taken.Contains(s) && TerrainAt(s) is not ("dangerous" or "obstructing")
                            && FogOfWar.HiddenAreaAt(EncounterNode, Encounter, Catalog, s) is null)
                .ToHashSet();
            var places = free.Select(s => (Corner: s, Squares: new Rect(s.X, s.Y, side, side).Cells().ToList()))
                .Where(p => p.Squares.All(free.Contains))
                .OrderBy(p => p.Squares.Min(s => wanted.Min(w => Apart(s, w))))
                .ThenBy(p => Apart(p.Corner, at)).ThenBy(p => p.Corner.Y).ThenBy(p => p.Corner.X)
                .Select(p => (Cell?)p.Corner);
            figure.Position = places.FirstOrDefault();
        }

        Log(figure.Position is null ? "spawnFitManual" : "spawnFitted", args: Args(("instance", figure.Instance)));
    }

    /// <summary>Terrain laid off the tiles extends the board (Planks and Passages between two tiles).</summary>
    private IEnumerable<Cell> OnTerrainTokens() =>
        Encounter.Tokens.Where(t => !t.Removed && t.Type is not null && (IsTerrain(t.Type) || TokenType(t.Type).StartsWith("plank", StringComparison.Ordinal)))
            .SelectMany(t => t.Area?.Cells() ?? []);

    private static int Apart(Cell a, Cell b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private void SetPosition(string figure, Cell square)
    {
        if (IsAdventurer(figure))
        {
            Encounter.Adventurers.First(a => a.Name == AdventurerOfCard(figure)).Position = square;
        }
        else if (Find(figure) is { } combatant)
        {
            combatant.Position = square;
        }
    }
}
