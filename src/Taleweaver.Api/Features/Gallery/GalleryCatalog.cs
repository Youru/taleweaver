using System.Globalization;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Features.Gallery;

/// <summary>A picture of the assets: a card (with its back), a tile, a token…</summary>
/// <param name="Detail">What tells two pictures of the same name apart: a Loot LVL, a colour, a side.</param>
/// <param name="Hidden">A secret of the story, or a picture nothing identifies: left out until the GM asks.</param>
/// <param name="Rotation">Degrees to turn it clockwise to read it: some cards are stored on their side.</param>
public sealed record GalleryPicture(
    string Image,
    string? Back,
    string Category,
    LocalizedText Name,
    string? Detail,
    string? Pack,
    bool Hidden,
    int Rotation = 0);

/// <summary>The categories, in the order the gallery offers them.</summary>
public static class GalleryCategory
{
    public const string Enemies = "enemies";
    public const string Allies = "allies";
    public const string Adventurers = "adventurers";
    public const string Items = "items";
    public const string Upgrades = "upgrades";
    public const string Disciplines = "disciplines";
    public const string Initiative = "initiative";
    public const string Loot = "loot";
    public const string Tiles = "tiles";
    public const string Tokens = "tokens";
    public const string Figures = "figures";
    public const string Portraits = "portraits";
    public const string Dice = "dice";
    public const string Art = "art";
    public const string Icons = "icons";
    public const string Templates = "templates";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All =
        [Enemies, Allies, Adventurers, Items, Upgrades, Disciplines, Initiative, Loot, Tiles, Tokens, Figures, Portraits, Dice, Art, Other, Icons, Templates];
}

/// <summary>
/// Every picture of the assets folders, sorted: what the catalogue knows takes its name and its secrecy from it, the
/// rest goes by its folder. A card nothing identifies counts as hidden: better one toggle too many than a spoiler.
/// </summary>
public sealed class GalleryCatalog(CatalogProvider catalogs, IOptions<ContentOptions> options, IWebHostEnvironment environment)
{
    private const string Prefix = "assets/";
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();
    private readonly ContentRoots _roots = new(options, environment);

    public async Task<IReadOnlyList<GalleryPicture>> AllAsync(CancellationToken cancellationToken) =>
        Build(await catalogs.GetAsync(cancellationToken), Files());

    /// <summary>The pictures on the disk, as the catalogue names them ("assets/act1/tiles/um01.jpg").</summary>
    private IReadOnlyList<string> Files() =>
        _roots.All.Select(r => Path.GetFullPath(Path.Combine(r, options.Value.AssetsDirectory)))
            .Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(IsPicture)
                .Select(file => Prefix + Path.GetRelativePath(root, file).Replace('\\', '/')))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static bool IsPicture(string file) =>
        ContentTypes.TryGetContentType(file, out var type) && type.StartsWith("image/", StringComparison.Ordinal);

    public static IReadOnlyList<GalleryPicture> Build(Catalog catalog, IReadOnlyList<string> files)
    {
        // The packaged app holds most pictures as WebP of the same name: compared without their extension
        var onDisk = files.Select(WithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var known = new Dictionary<string, GalleryPicture>(StringComparer.OrdinalIgnoreCase);
        foreach (var picture in Known(catalog).Where(p => onDisk.Contains(WithoutExtension(p.Image))))
        {
            var key = WithoutExtension(picture.Image);
            // Two cards of the same picture: the first names it, one secret is enough to hide it
            known[key] = known.TryGetValue(key, out var first)
                ? first with { Hidden = first.Hidden || picture.Hidden, Back = first.Back ?? picture.Back }
                : picture with { Back = picture.Back is { } back && onDisk.Contains(WithoutExtension(back)) ? back : null };
        }

        var backs = known.Values.Select(p => p.Back).OfType<string>().Select(WithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var packs = known.Values.Where(p => p.Pack is not null).GroupBy(p => Source(p.Image), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.GroupBy(p => p.Pack).MaxBy(same => same.Count())!.Key, StringComparer.OrdinalIgnoreCase);
        var adventurers = catalog.Packs.SelectMany(p => p.Adventurers).Where(a => !a.Hidden).SelectMany(KeysOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = files.Where(f => !known.ContainsKey(WithoutExtension(f)) && !backs.Contains(WithoutExtension(f)))
            .Select(f => FromFolder(f, packs.GetValueOrDefault(Source(f)), adventurers));

        return known.Values.Concat(unknown)
            .OrderBy(p => GalleryCategory.All.ToList().IndexOf(p.Category))
            .ThenBy(p => p.Name.GetValueOrDefault("en") ?? p.Name.Values.FirstOrDefault(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Image, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IEnumerable<GalleryPicture> Known(Catalog catalog)
    {
        var mapped = catalog.Packs.SelectMany(p => p.Manifest.HiddenCards.Values).SelectMany(v => v).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Secret(string id, params string?[] images) =>
            mapped.Contains(id) || images.OfType<string>().Any(i => mapped.Contains(i) || InHiddenFolder(i));

        var openFigures = catalog.Packs.SelectMany(p => p.Combatants).Where(c => !Secret(c.Id, c.Image)).Select(c => c.Family)
            .Concat(catalog.Packs.SelectMany(p => p.Adventurers).Where(a => !a.Hidden).SelectMany(KeysOf))
            .Except(catalog.Packs.SelectMany(p => p.Adventurers).Where(a => a.Hidden).SelectMany(KeysOf), StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var pack in catalog.Packs)
        {
            foreach (var c in pack.Combatants.Where(c => c.Image is not null))
            {
                var detail = string.Join(" · ", new[] { c.LootLevel, c.Activation }.Where(d => !string.IsNullOrEmpty(d)));
                yield return new(c.Image!, c.ImageBack, c.Kind == "command" ? GalleryCategory.Allies : GalleryCategory.Enemies, c.Name,
                    detail.Length > 0 ? detail : null, pack.Id, Secret(c.Id, c.Image));
            }

            foreach (var a in pack.Adventurers.Where(a => a.Image is not null))
            {
                yield return new(a.Image!, a.ImageBack, GalleryCategory.Adventurers, a.Name, null, pack.Id, a.Hidden || Secret(a.Id, a.Image));
            }

            foreach (var i in pack.Items.Where(i => i.Image is not null))
            {
                yield return new(i.Image!, i.ImageBack, GalleryCategory.Items, i.Name, i.Tier, pack.Id, i.Story || Secret(i.Id, i.Image));
            }

            foreach (var u in pack.ItemUpgrades.Where(u => u.Image is not null))
            {
                yield return new(u.Image!, null, GalleryCategory.Upgrades, u.Name, null, pack.Id, Secret(u.Id, u.Image));
            }

            foreach (var d in pack.Disciplines.Where(d => d.Image is not null))
            {
                var story = d.Tree is not (Discipline.FamiliarTree or Discipline.ExaltedTree) && d.Story;
                yield return new(d.Image!, null, GalleryCategory.Disciplines, d.Name, d.Level is { } level ? $"{d.Tree} {level}" : d.Tree, pack.Id,
                    story || Secret(d.Id, d.Image), RotationOf(d.Image!));
            }

            foreach (var c in pack.InitiativeCards.Where(c => c.Image is not null))
            {
                yield return new(c.Image!, null, GalleryCategory.Initiative, Named(c.Label), c.Group is { Count: 2 } g ? $"{g[0]}-{g[1]}" : c.Border, pack.Id,
                    c.Hidden || Secret(c.Id, c.Image));
            }

            foreach (var tile in pack.Tiles.Where(t => t.Image is not null))
            {
                yield return new(tile.Image!, null, GalleryCategory.Tiles, Named(tile.Name), tile.Theme, pack.Id, InHiddenFolder(tile.Image!));
            }

            foreach (var token in pack.Tokens)
            {
                GalleryPicture Token(string image, string? detail, string? back = null) =>
                    new(image, back, GalleryCategory.Tokens, token.Name, detail, pack.Id, InHiddenFolder(image));
                if (token.Image is not null) yield return Token(token.Image, token.Variant, token.ImageBack);
                foreach (var (colour, image) in token.Colors ?? new Dictionary<string, string>()) yield return Token(image, colour);
                foreach (var image in token.ImageVariants) yield return Token(image, token.Variant);
            }

            foreach (var (id, images) in pack.TokenImageVariants.Concat(pack.TokenNumberedImages))
            {
                var name = catalog.FindToken(id)?.Name;
                foreach (var (image, i) in images.Select((image, i) => (image, i)))
                {
                    yield return new(image, null, GalleryCategory.Tokens, name ?? Named(Words(image)), (i + 1).ToString(CultureInfo.InvariantCulture), pack.Id, InHiddenFolder(image));
                }
            }

            foreach (var die in pack.Dice.Where(d => d.Image is not null))
            {
                yield return new(die.Image!, null, GalleryCategory.Dice, die.Name, null, pack.Id, false);
            }

            foreach (var c in pack.Combatants.Where(c => c.Miniature is not null))
            {
                yield return new(c.Miniature!, null, GalleryCategory.Figures, c.Name, null, pack.Id, !openFigures.Contains(c.Family));
            }

            foreach (var (key, figure) in pack.Manifest.Figures)
            {
                yield return new(figure.Image, null, GalleryCategory.Figures, Named(Words(key)), null, pack.Id, !IsOpenFigure(key));
            }

            foreach (var (key, portrait) in pack.Manifest.Portraits)
            {
                yield return new(portrait, null, GalleryCategory.Portraits, Named(Words(key)), null, pack.Id, !IsOpenFigure(key));
            }
        }

        // "enslaved-spirit-3" is one of a public family; "cave-sickle-queen" is not
        bool IsOpenFigure(string key) =>
            openFigures.Contains(key) || (key.LastIndexOf('-') is > 0 and var cut && int.TryParse(key[(cut + 1)..], out _) && openFigures.Contains(key[..cut]));
    }

    /// <summary>A picture of no catalogue: its folder says what it is.</summary>
    private static GalleryPicture FromFolder(string image, string? pack, HashSet<string> adventurers)
    {
        var folders = image.Split('/')[1..^1];
        bool In(params string[] parts) => folders.Any(f => parts.Any(p => f.Contains(p, StringComparison.OrdinalIgnoreCase)));
        var (category, secret) = folders switch
        {
            ["templates", ..] => (GalleryCategory.Templates, false),
            ["rulebook", "art", ..] => (GalleryCategory.Art, false),
            ["rulebook", ..] => (GalleryCategory.Icons, false),
            _ when In("token") => (GalleryCategory.Tokens, false),
            _ when In("tile", "sheets") => (GalleryCategory.Tiles, false),
            _ when In("dice") => (GalleryCategory.Dice, false),
            _ when In("loot") => (GalleryCategory.Loot, false),
            _ when In("components", "mod-ui") => (GalleryCategory.Other, false),
            _ when In("standee") => (GalleryCategory.Figures, true),
            _ when In("portrait") => (GalleryCategory.Portraits, true),
            _ when In("adventurer", "variant-") => (GalleryCategory.Adventurers, !adventurers.Any(a => Path.GetFileName(image).StartsWith(a + "-", StringComparison.OrdinalIgnoreCase))),
            _ when In("initiative") => (GalleryCategory.Initiative, true),
            _ when In("upgrade") => (GalleryCategory.Upgrades, true),
            _ when In("discipline", "esper", "familiar") => (GalleryCategory.Disciplines, true),
            _ when In("item", "medium") => (GalleryCategory.Items, true),
            _ when In("companion") => (GalleryCategory.Allies, true),
            _ when In("combatant", "large") => (GalleryCategory.Enemies, true),
            _ when In("card") => (GalleryCategory.Other, true),
            _ => (GalleryCategory.Other, false),
        };
        return new(image, null, category, Named(Words(image)), null, pack, secret || InHiddenFolder(image), category == GalleryCategory.Disciplines ? RotationOf(image) : 0);
    }

    private static IEnumerable<string> KeysOf(Adventurer a) =>
        a.Name.Values.Append(a.Figure).Append(a.Id[(a.Id.LastIndexOf('/') + 1)..]).OfType<string>().Select(k => k.Replace(' ', '-'));

    private static bool InHiddenFolder(string image) =>
        image.Split('/')[..^1].Any(f => f.Contains("hidden", StringComparison.OrdinalIgnoreCase));

    /// <summary>The Discipline cards of the core box are stored on their side (assets/act1/README.md).</summary>
    private static int RotationOf(string image) => image.Contains("/disciplines/", StringComparison.OrdinalIgnoreCase) ? 270 : 0;

    /// <summary>"assets/act1", "assets/expansions/be1": where a pack's pictures are.</summary>
    private static string Source(string image)
    {
        var folders = image.Split('/')[..^1];
        return string.Join('/', folders.Take(folders.Length > 1 && folders[1] is "expansions" or "bounties" ? 3 : 2));
    }

    private static string WithoutExtension(string image) => Path.ChangeExtension(image, null);

    private static LocalizedText Named(string name) => new Dictionary<string, string> { ["en"] = name };

    /// <summary>"assets/…/animate-knight-lowres.png" → "Animate knight".</summary>
    private static string Words(string image)
    {
        var name = WithoutExtension(image[(image.LastIndexOf('/') + 1)..]).Replace("-lowres", "", StringComparison.Ordinal).Replace('-', ' ').Replace('_', ' ').Trim();
        return name.Length == 0 ? image : char.ToUpperInvariant(name[0]) + name[1..];
    }
}
