using System.Globalization;
using System.Text.RegularExpressions;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Engine;

/// <summary>
/// The party's items (rulebook ch. 6, p. 25): the Party Stash, what each adventurer has equipped or in their
/// Pack, and what was gained but not handed out yet. The GM moves the cards; the engine only keeps the count
/// (limits are the table's to respect: the front warns, nothing is refused but what cannot be).
/// </summary>
internal sealed partial class Session
{
    public const string StashOwner = "stash";
    public const string UnassignedOwner = "unassigned";
    public const string EquippedSlot = "equipped";
    public const string PackSlot = "pack";

    private static class ItemErrors
    {
        public static Error UnknownUpgrade(string? id) => Error.NotFound("Items.UnknownUpgrade", $"No Item Upgrade '{id}' in the catalogue.");

        public static Error UnknownItem(string? id) => Error.NotFound("Items.UnknownItem", $"No item '{id}' in the catalogue.");

        public static Error NotOwned(string? id) => Error.NotFound("Items.NotOwned", $"The party holds no item '{id}'.");

        public static Error UnknownOwner(string? owner) =>
            Error.Validation("Items.UnknownOwner", $"'{owner}' is neither an adventurer of the party, \"{StashOwner}\" nor \"{UnassignedOwner}\".");

        public static Error NotEnoughGold(int price, int gold) => Error.Conflict("Items.NotEnoughGold", $"The item costs {price} Gold, the party has {gold}.");

        public static Error NotDrawnYet(string? id) => Error.Conflict("Items.NotDrawnYet", $"Item '{id}' is still to be drawn: choose its card first.");

        public static Error NotMaterial(string? id) => Error.Validation("Items.NotMaterial", $"'{id}' is not a Material: it cannot be traded in.");

        public static Error UnknownToken(string? token) => Error.NotFound("Items.UnknownToken", $"No token '{token}' in the catalogue.");

        public static readonly Error NoExchange =
            Error.Conflict("Items.NoExchange", "This encounter imposes its participants: no exchange with the others.");

        public static readonly Error TokenNeedsSquare = Error.Validation("Items.TokenNeedsSquare", "Say on which square the token goes.");
    }

    private Result ExecuteItemCommand(GameCommand command) => command.Type switch
    {
        GameCommands.AddItem => AddItem(command),
        GameCommands.MoveItem => MoveItem(command),
        GameCommands.DiscardItem => DiscardItem(command),
        GameCommands.FlipItem => FlipItem(command),
        GameCommands.UseItem => UseItem(command),
        GameCommands.UnlockUpgrade => UnlockUpgrade(command.Item),
        GameCommands.AttachUpgrade => AttachUpgrade(command),
        GameCommands.DetachUpgrade => DetachUpgrade(command),
        GameCommands.TradeMaterial => TradeMaterial(command),
        _ => GameEngine.Errors.UnknownCommand(command.Type),
    };

    /// <summary>An imposed participant exchanges with none of the others, the Stash included (play-spec A2).</summary>
    private bool ExchangeBarred(List<OwnedItem> from, string? to)
    {
        if (State.Encounter?.Participants is not { } participants || ReferenceEquals(from, State.Campaign.Unassigned))
        {
            return false;
        }

        var giver = OwnerOf(from);
        var taker = Member(to)?.Name;
        if (giver == taker)
        {
            return false;
        }

        var gives = giver is not null && participants.Contains(giver);
        var takes = taker is not null && participants.Contains(taker);
        // Into the Stash is always allowed (p. 24)
        return gives != takes && taker is not null;
    }

    private Result AddItem(GameCommand command)
    {
        if (Catalog.FindItem(command.Item) is not { } card)
        {
            return ItemErrors.UnknownItem(command.Item);
        }

        if (ItemList(command.Owner, command.Slot) is not { } list)
        {
            return ItemErrors.UnknownOwner(command.Owner);
        }

        var price = Math.Max(0, command.Value ?? 0);
        if (price > State.Campaign.Gold)
        {
            return ItemErrors.NotEnoughGold(price, State.Campaign.Gold);
        }

        // The card drawn for an item still to be drawn (Item Loot…) takes its place in the game.
        OwnedItem? replaced = null;
        if (command.Replaces is { } replaces)
        {
            if (FindOwned(replaces) is not { Owned.Item: null } found)
            {
                return ItemErrors.NotOwned(replaces);
            }

            replaced = found.Owned;
            found.List.Remove(found.Owned);
        }

        State.Campaign.Gold -= price;
        var owned = new OwnedItem
        {
            Id = replaced?.Id ?? NewItemId(),
            Item = card.Id,
            Source = replaced?.Source ?? "gm",
            Flipped = false,
        };
        list.Add(owned);
        if (replaced is not null)
        {
            OfferReequip(Member(command.Owner));
        }

        State.Campaign.Items.Add(card.Id);
        Log("itemAdded", args: Args(("item", card.Id), ("id", owned.Id), ("owner", command.Owner), ("slot", SlotOf(command.Owner, command.Slot)),
            ("price", price > 0 ? Number(price) : null), ("gold", price > 0 ? Number(State.Campaign.Gold) : null), ("drawn", replaced is null ? null : "true")));
        return Result.Success();
    }

    private Result UnlockUpgrade(string? id)
    {
        if (Catalog.FindUpgrade(id) is not { } upgrade)
        {
            return ItemErrors.UnknownUpgrade(id);
        }

        if (!State.Campaign.UnlockedUpgrades.Contains(upgrade.Id))
        {
            State.Campaign.UnlockedUpgrades.Add(upgrade.Id);
        }

        Log("upgradeUnlocked", args: Args(("upgrade", upgrade.Id)));
        return Result.Success();
    }

    /// <summary>An Item Upgrade put on a card (p. 28): bought for its price, or free for a Material traded in.</summary>
    private Result AttachUpgrade(GameCommand command)
    {
        if (Catalog.FindUpgrade(command.Item) is not { } upgrade)
        {
            return ItemErrors.UnknownUpgrade(command.Item);
        }

        if (FindOwned(command.Instance) is not { } found)
        {
            return ItemErrors.NotOwned(command.Instance);
        }

        var price = Math.Max(0, command.Value ?? 0);
        if (price > State.Campaign.Gold)
        {
            return ItemErrors.NotEnoughGold(price, State.Campaign.Gold);
        }

        State.Campaign.Gold -= price;
        found.Owned.Upgrades.Add(upgrade.Id);
        Log("upgradeAttached", args: Args(("upgrade", upgrade.Id), ("item", found.Owned.Item), ("id", found.Owned.Id),
            ("price", price > 0 ? Number(price) : null), ("gold", price > 0 ? Number(State.Campaign.Gold) : null)));
        return Result.Success();
    }

    private Result DetachUpgrade(GameCommand command)
    {
        if (FindOwned(command.Instance) is not { } found || !found.Owned.Upgrades.Remove(command.Item ?? ""))
        {
            return ItemErrors.NotOwned(command.Item);
        }

        Log("upgradeDetached", args: Args(("upgrade", command.Item), ("id", found.Owned.Id)));
        return Result.Success();
    }

    /// <summary>What a Material is worth in Gold (p. 28).</summary>
    private const int MaterialGold = 25;

    /// <summary>A Material traded in (p. 28): one of its three benefits, and the card goes back to the Monster Loot deck.</summary>
    private Result TradeMaterial(GameCommand command)
    {
        if (FindOwned(command.Instance) is not { } found)
        {
            return ItemErrors.NotOwned(command.Instance);
        }

        if (Catalog.FindItem(found.Owned.Item)?.Tags.Contains("MATERIAL") != true || command.Onto == command.Instance)
        {
            return ItemErrors.NotMaterial(command.Onto ?? command.Instance);
        }

        if (command.Item is null && command.Onto is not null)
        {
            return ItemErrors.UnknownUpgrade(null);
        }

        // Refused before the card leaves the party; its benefit follows it in the journal
        if (command.Item is not null && Catalog.FindUpgrade(command.Item) is null)
        {
            return ItemErrors.UnknownUpgrade(command.Item);
        }

        if (command.Onto is not null && FindOwned(command.Onto) is null)
        {
            return ItemErrors.NotOwned(command.Onto);
        }

        found.List.Remove(found.Owned);
        ReturnMonsterLoot(found.Owned.Item);
        Log("materialTraded", args: Args(("item", found.Owned.Item), ("id", found.Owned.Id)));
        if (command.Onto is not null)
        {
            return AttachUpgrade(GameCommand.AttachUpgrade(command.Onto, command.Item!, 0));
        }

        if (command.Item is not null)
        {
            return UnlockUpgrade(command.Item);
        }

        State.Campaign.Gold += MaterialGold;
        Log("gainGold", args: Args(("amount", Number(MaterialGold)), ("gold", Number(State.Campaign.Gold))));
        return Result.Success();
    }

    private Result MoveItem(GameCommand command)
    {
        if (FindOwned(command.Instance) is not { } found)
        {
            return ItemErrors.NotOwned(command.Instance);
        }

        if (ItemList(command.Owner, command.Slot) is not { } list)
        {
            return ItemErrors.UnknownOwner(command.Owner);
        }

        if (command.Option == "unassigned" && !ReferenceEquals(found.List, State.Campaign.Unassigned))
        {
            return Error.Conflict("Items.AlreadyHandedOut", $"'{command.Instance}' was handed out already.");
        }

        if (ExchangeBarred(found.List, command.Owner))
        {
            return ItemErrors.NoExchange;
        }

        if (ReferenceEquals(found.List, State.Campaign.Stash) && command.Owner != StashOwner && !InStoryRound())
        {
            Log("stashOutsideStoryRound", args: Args(("item", found.Owned.Item), ("owner", command.Owner)));
        }

        // Gained: from a reward, or from another adventurer (p. 70)
        if (Member(command.Owner) is { } taker && !ReferenceEquals(found.List, State.Campaign.Stash) && OwnerOf(found.List) != taker.Name)
        {
            OfferReequip(taker);
        }

        found.List.Remove(found.Owned);
        list.Add(found.Owned);
        Log("itemMoved", args: Args(("item", found.Owned.Item), ("id", found.Owned.Id), ("owner", command.Owner), ("slot", SlotOf(command.Owner, command.Slot))));
        return Result.Success();
    }

    private Result DiscardItem(GameCommand command)
    {
        if (FindOwned(command.Instance) is not { } found)
        {
            return ItemErrors.NotOwned(command.Instance);
        }

        found.List.Remove(found.Owned);
        ReturnMonsterLoot(found.Owned.Item);
        var gold = Math.Max(0, command.Value ?? 0);
        if (gold > 0)
        {
            State.Campaign.Gold += gold;
            Log("itemSold", args: Args(("item", found.Owned.Item), ("id", found.Owned.Id), ("amount", Number(gold)), ("gold", Number(State.Campaign.Gold))));
        }
        else
        {
            Log("itemDiscarded", args: Args(("item", found.Owned.Item), ("id", found.Owned.Id)));
        }

        return Result.Success();
    }

    /// <summary>
    /// Restore (p. 18): every card in play, in a Pack or in the Stash Un-Flipped. A DOUBLE item is two cards (p. 27):
    /// the side up is the one chosen, it stays.
    /// </summary>
    private void UnflipCards()
    {
        var campaign = State.Campaign;
        var cards = campaign.Party.SelectMany(a => a.Equipped.Concat(a.Pack)).Concat(campaign.Stash).Concat(campaign.Unassigned);
        foreach (var owned in cards.Where(o => o.Flipped && !IsDouble(o.Item)).ToList())
        {
            owned.Flipped = false;
            Log("itemFlipped", args: Args(("item", owned.Item), ("id", owned.Id), ("flipped", "false")));
        }
    }

    private bool IsDouble(string? id) =>
        Catalog.FindItem(id) is { } item && (item.Tags.Contains("DOUBLE") || item.BackSide?.Tags.Contains("DOUBLE") == true);

    private Result FlipItem(GameCommand command)
    {
        if (FindOwned(command.Instance) is not { } found)
        {
            return ItemErrors.NotOwned(command.Instance);
        }

        found.Owned.Flipped = command.Active ?? !found.Owned.Flipped;
        Log("itemFlipped", args: Args(("item", found.Owned.Item), ("id", found.Owned.Id), ("flipped", found.Owned.Flipped ? "true" : "false")));
        return Result.Success();
    }

    /// <summary>An item used: discarded if it says so, and its token placed on the board (an encounter must be in progress).</summary>
    private Result UseItem(GameCommand command)
    {
        if (FindOwned(command.Instance) is not { } found)
        {
            return ItemErrors.NotOwned(command.Instance);
        }

        if (found.Owned.Item is null)
        {
            return ItemErrors.NotDrawnYet(command.Instance);
        }

        BoardToken? placed = null;
        if (command.Token is { } tokenId)
        {
            if (State.Encounter is not { Ended: false } encounter)
            {
                return GameEngine.Errors.NotInEncounter;
            }

            if (Catalog.FindToken(tokenId) is not { } type)
            {
                return ItemErrors.UnknownToken(tokenId);
            }

            if (command.To is not { } at)
            {
                return ItemErrors.TokenNeedsSquare;
            }

            var (w, h) = TokenSize(type.Size);
            placed = new BoardToken
            {
                Id = $"item-token-{encounter.Tokens.Count + 1}",
                Key = TokenType(type.Id),
                Type = type.Id,
                Area = new Rect(at.X, at.Y, w, h),
            };
            encounter.Tokens.Add(placed);
        }

        var discard = command.Active ?? false;
        if (discard)
        {
            found.List.Remove(found.Owned);
        }

        Log("itemUsed", args: Args(("item", found.Owned.Item), ("id", found.Owned.Id), ("owner", OwnerOf(found.List)),
            ("discarded", discard ? "true" : null), ("token", placed?.Type), ("at", placed?.Area is { } a ? $"{a.X},{a.Y}" : null)));
        return Result.Success();
    }

    /// <summary>"2x1" → (2, 1); 1×1 when unknown.</summary>
    private static (int W, int H) TokenSize(string? size)
    {
        var match = size is null ? Match.Empty : Regex.Match(size, @"^(\d+)x(\d+)$", RegexOptions.IgnoreCase);
        return match.Success
            ? (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))
            : (1, 1);
    }

    /// <summary>Gained during the game (loot, scenario reward): waits for the GM to hand it out.</summary>
    private OwnedItem GainOwned(string? item, string source, IReadOnlyList<string>? tiers = null, string? type = null, AdventurerState? to = null)
    {
        var owned = new OwnedItem
        {
            Id = NewItemId(),
            Item = item,
            Tiers = item is null && tiers is { Count: > 0 } ? tiers.ToList() : null,
            Type = item is null ? type : null,
            Source = source,
        };
        var list = to is null ? State.Campaign.Unassigned
            : Catalog.FindItem(item) is { IsCompanion: true } ? CompanionSpace(to)
            : to.Pack;
        list.Add(owned);
        OfferReequip(to);
        return owned;
    }

    /// <summary>A Companion never goes in the Pack (p. 71): its own space, else the Party Stash.</summary>
    private List<OwnedItem> CompanionSpace(AdventurerState member) =>
        member.Equipped.Any(o => Catalog.FindItem(o.Item) is { IsCompanion: true }) ? State.Campaign.Stash : member.Equipped;

    private bool InStoryRound() =>
        State.Campaign.StoryRound is { } round && round.Phase != StoryRoundPhases.SideQuest && State.Encounter is not { Ended: false };

    private string NewItemId() => $"item-{++State.Campaign.ItemCount}";

    /// <summary>The list an owner and slot designate, null when there is no such owner.</summary>
    private List<OwnedItem>? ItemList(string? owner, string? slot)
    {
        switch (owner)
        {
            case StashOwner:
                return State.Campaign.Stash;
            case UnassignedOwner:
                return State.Campaign.Unassigned;
        }

        var adventurer = State.Campaign.Party.FirstOrDefault(a => string.Equals(a.Name, owner, StringComparison.OrdinalIgnoreCase));
        return adventurer is null ? null : slot == PackSlot ? adventurer.Pack : adventurer.Equipped;
    }

    private static string? SlotOf(string? owner, string? slot) =>
        owner is StashOwner or UnassignedOwner ? null : slot == PackSlot ? PackSlot : EquippedSlot;

    private string? OwnerOf(List<OwnedItem> list) =>
        State.Campaign.Party.FirstOrDefault(a => ReferenceEquals(a.Equipped, list) || ReferenceEquals(a.Pack, list))?.Name;

    private (OwnedItem Owned, List<OwnedItem> List)? FindOwned(string? id)
    {
        if (id is null)
        {
            return null;
        }

        var lists = new[] { State.Campaign.Unassigned, State.Campaign.Stash }
            .Concat(State.Campaign.Party.SelectMany(a => new[] { a.Equipped, a.Pack }));
        foreach (var list in lists)
        {
            if (list.FirstOrDefault(i => i.Id == id) is { } owned)
            {
                return (owned, list);
            }
        }

        return null;
    }
}
