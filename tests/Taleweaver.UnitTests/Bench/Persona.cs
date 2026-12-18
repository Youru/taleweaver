using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Bench;

/// <summary>How a group of players decides (act1-testbench-spec §4): what the bench answers for them.</summary>
public sealed record Persona
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public int Players { get; init; } = 4;

    /// <summary>The adventurers the party sets out with.</summary>
    public IReadOnlyList<string> Party { get; init; } = ["Nightingale", "Remi", "Zeke", "Rook"];

    /// <summary>Chance to pass a Skill Check.</summary>
    public double PassRate { get; init; } = 0.6;

    /// <summary>Chance to win an encounter.</summary>
    public double WinRate { get; init; } = 0.75;

    /// <summary>first, last or random: how a story choice is made.</summary>
    public string Choice { get; init; } = "random";

    public bool Shops { get; init; }

    public bool Learns { get; init; }

    public bool Sells { get; init; }

    /// <summary>Hands the loot out to the adventurers (otherwise it stays unassigned, then in the stash).</summary>
    public bool HandsOutLoot { get; init; } = true;

    /// <summary>On a game over: play the last encounter again (otherwise the game ends there).</summary>
    public bool Retries { get; init; } = true;

    /// <summary>Share of the map tokens activated during an encounter.</summary>
    public double TokenRate { get; init; } = 0.5;

    /// <summary>Turns played before the encounter's outcome is reached.</summary>
    public int Turns { get; init; } = 3;

    /// <summary>Side Quests and Bounties taken before Venturing Forth.</summary>
    public bool TakesQuests { get; init; }

    /// <summary>Completes the encounters' Achievements when it can.</summary>
    public bool Achieves { get; init; }

    /// <summary>Moves items around, tries illegal moves, answers then corrects (the engine must refuse what is wrong).</summary>
    public bool Chaotic { get; init; }

    /// <summary>A player leaves then comes back: an adventurer set Unselectable then back, mid-Act.</summary>
    public bool Irregular { get; init; }

    /// <summary>Heads for the steps no earlier game of the bench went through (spec §6): each answer is tried, the one that leads nearest is kept.</summary>
    public bool Explores { get; init; }

    public GameOptions? Options { get; init; }

    public static readonly IReadOnlyDictionary<string, Persona> All = new[]
    {
        new Persona { Id = "P1", Name = "Optimisateurs", PassRate = 0.8, WinRate = 0.95, Choice = "first", Shops = true, Learns = true, TokenRate = 0.8 },
        new Persona { Id = "P2", Name = "Bourrins", PassRate = 0.6, WinRate = 0.8, Choice = "last", HandsOutLoot = false, Turns = 6, TokenRate = 0.2 },
        new Persona { Id = "P3", Name = "Tacticiens", Players = 3, PassRate = 0.7, WinRate = 0.9, Choice = "first", Learns = true, TokenRate = 1, Turns = 2 },
        new Persona { Id = "P4", Name = "Complétistes", PassRate = 0.7, WinRate = 0.85, Shops = true, Learns = true, TokenRate = 1, TakesQuests = true, Achieves = true },
        new Persona { Id = "P5", Name = "Conteurs", PassRate = 0.5, WinRate = 0.7, Choice = "last", Learns = true, TakesQuests = true },
        new Persona { Id = "P6", Name = "Débutants", PassRate = 0.4, WinRate = 0.5, HandsOutLoot = false, TokenRate = 0.3 },
        new Persona { Id = "P7", Name = "Famille", Players = 2, PassRate = 0.5, WinRate = 0.7, Options = new GameOptions { NoPlayerElimination = true, UrgencyLimit = 5 } },
        new Persona { Id = "P8", Name = "Solo", Players = 1, Party = ["Nightingale", "Rook"], PassRate = 0.6, WinRate = 0.75, Learns = true },
        new Persona { Id = "P9", Name = "Duo", Players = 2, PassRate = 0.6, WinRate = 0.8, Shops = true, Chaotic = false, Learns = true },
        new Persona { Id = "P10", Name = "Vétérans", PassRate = 0.6, WinRate = 0.6, Choice = "first", Learns = true, Shops = true, Options = new GameOptions { TougherMobs = true, UrgencyLimit = 3 } },
        new Persona { Id = "P11", Name = "Chaotiques", PassRate = 0.5, WinRate = 0.7, Chaotic = true, Shops = true, Sells = true, TakesQuests = true },
        new Persona { Id = "P12", Name = "Malchanceux", PassRate = 0.1, WinRate = 0.15, TokenRate = 0.3 },
        new Persona { Id = "P13", Name = "Pressés", Players = 3, PassRate = 0.6, WinRate = 0.85, Choice = "first", HandsOutLoot = false, TokenRate = 0, Turns = 1 },
        new Persona { Id = "P14", Name = "Irréguliers", PassRate = 0.6, WinRate = 0.75, Irregular = true, Learns = true },
        new Persona { Id = "P15", Name = "Avares", PassRate = 0.6, WinRate = 0.8, Sells = true },
        new Persona { Id = "P16", Name = "Explorateurs", HandsOutLoot = false, TokenRate = 0.3, Turns = 1, Explores = true },
    }.ToDictionary(p => p.Id);
}

/// <summary>One game of the plan (spec §7).</summary>
public sealed record BenchPlan(int Number, Persona Persona, int Seed, string Aim)
{
    public static IReadOnlyList<BenchPlan> Act1()
    {
        var p = Persona.All;
        return
        [
            new(1, p["P1"], 101, "parcours de référence, victoire nette"),
            new(2, p["P2"], 102, "options de combat"),
            new(3, p["P3"], 103, "tous les jetons et totems"),
            new(4, p["P4"], 104, "détours, quêtes et succès"),
            new(5, p["P5"], 105, "choix narratifs inverses de la partie 1"),
            new(6, p["P6"], 106, "défaites, reprise de rencontre"),
            new(7, p["P6"] with { Retries = false }, 107, "défaites, fin de partie choisie"),
            new(8, p["P7"], 108, "règles d'aide"),
            new(9, p["P8"], 109, "solo, 2 aventuriers"),
            new(10, p["P8"] with { Party = ["Nightingale", "Remi", "Zeke", "Rook"] }, 110, "solo, 4 aventuriers"),
            new(11, p["P9"], 111, "duo, transferts d'objets"),
            new(12, p["P10"], 112, "difficulté maximale"),
            new(13, p["P10"], 113, "défaites tardives"),
            new(14, p["P11"], 114, "corrections, retours arrière"),
            new(15, p["P11"], 115, "déplacements d'objets illégaux"),
            new(16, p["P12"], 116, "chemins de défaite"),
            new(17, p["P12"] with { Options = new GameOptions { NoPlayerElimination = true } }, 117, "défaites avec l'aide"),
            new(18, p["P13"], 118, "chemin le plus court, aucun achat"),
            new(19, p["P14"], 119, "retrait et retour d'un aventurier, export/import"),
            new(20, p["P15"], 120, "économie, ventes"),
            new(21, p["P4"] with { Choice = "last" }, 121, "dirigée : options inverses des complétistes"),
            new(22, p["P1"] with { Choice = "last", PassRate = 0.3 }, 122, "dirigée : tests ratés, autres branches"),
            .. Enumerable.Range(23, 10).Select(n => new BenchPlan(n, p["P16"], 100 + n, "dirigée : étapes jamais visitées")),
        ];
    }
}
