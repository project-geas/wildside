// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;

namespace Wol.Games.Wild3;

/// <summary>One retail shop listing resolved with its disc name and description from <see cref="Wild3Catalog"/>.</summary>
public readonly record struct Wild3ShopListing(int ItemId, string Name, string Description, int BuyPrice, int SellPrice);

public readonly record struct Wild3ShopEntry(int ItemId, int BuyPrice, int? FixedSellPrice = null)
{
    /// <summary>Retail sell value (<c>SCUS_972.03 0x00298C18</c>): raw <c>Price / 2</c> unaffected by buy discounts or Black Market markup.</summary>
    public int SellPrice => FixedSellPrice ?? Math.Max(1, BuyPrice / 2);
}

/// <summary>
/// Godot-free Wild Arms 3 town item shop: buys and sells retail items directly against <see cref="Wild3World"/>'s
/// authoritative Gella balance and 256-slot item inventory.
/// </summary>
public sealed class Wild3Shop(IReadOnlyList<Wild3ShopEntry> stock)
{
    public IReadOnlyList<Wild3ShopEntry> Stock { get; } = stock;

    /// <summary>Resolves all shop entries with their retail names and descriptions from <paramref name="catalog"/>.</summary>
    public IReadOnlyList<Wild3ShopListing> DescribeStock(Wild3Catalog catalog)
    {
        var list = new List<Wild3ShopListing>(Stock.Count);
        foreach (Wild3ShopEntry e in Stock)
        {
            string name = e.ItemId >= 0 && e.ItemId < catalog.ItemNames.Count && catalog.ItemNames[e.ItemId].Length > 0 ? catalog.ItemNames[e.ItemId] : $"Item #{e.ItemId}";
            string desc = catalog.FormatItemDescription(e.ItemId);
            list.Add(new Wild3ShopListing(e.ItemId, name, desc, e.BuyPrice, e.SellPrice));
        }
        return list;
    }

    /// <summary>
    /// Builds a shop stock priced directly from retail <see cref="Wild3Executable.ItemRecords"/> (<c>0x002E7A88</c>)
    /// using <see cref="Wild3Executable.EffectiveBuyPrice"/> (<c>0x18CF00</c>).
    /// </summary>
    public static Wild3Shop FromRetailItemIds(IReadOnlyList<int> itemIds, IReadOnlyList<Wild3ItemRecord> items, bool hasDiscountItem = false)
    {
        var entries = new List<Wild3ShopEntry>(itemIds.Count);
        foreach (int id in itemIds)
        {
            if (id < 0 || id >= items.Count) continue;
            entries.Add(new Wild3ShopEntry(id, Wild3Executable.EffectiveBuyPrice(items[id].Price, hasDiscountItem), RetailSellPrice(id, items)));
        }
        return new Wild3Shop(entries);
    }

    /// <summary>Retail World Screen item ID (<c>0x1F</c>): hidden from the town shop once owned (<c>SCUS_972.03 0x2986B0</c>).</summary>
    public const int WorldScreenItemId = 0x1F;

    /// <summary>Retail game flag (<c>0x79A</c> / 1946) hiding EX File Key (<c>#97</c>) in the Black Market once purchased (<c>0x298A08</c>/<c>0x299334</c>).</summary>
    public const int ExFileKeyPurchasedFlag = 0x79A;

    /// <summary>Retail game flag (<c>0x7B1</c> / 1969) set when acquiring the Black Market EX File Key (<c>#97</c>, <c>0x299308..0x29930C</c>).</summary>
    public const int ExFileKeyAcquiredFlag = 0x7B1;

    /// <summary>Retail base game-flag offset (<c>itemId + 0xF3B</c>) unlocking discovered Ward Gears in the Black Market (<c>0x298998</c>).</summary>
    public const int BlackMarketGearFlagOffset = 0xF3B;

    /// <summary>
    /// Retail Black Market buy price (<c>SCUS_972.03 0x298A80..0x298AA0</c> + <c>0x18CF00</c>):
    /// multiplies <c>|Price|</c> by 50, caps at 9,999,999, and halves when item <c>0x9A</c> is held.
    /// </summary>
    public static int RetailBlackMarketPrice(int rawPrice, bool hasDiscountItem = false)
    {
        long scaled = Math.Abs((long)rawPrice) * 50L;
        int capped = (int)Math.Min(9_999_999L, scaled);
        return Wild3Executable.EffectiveBuyPrice(capped, hasDiscountItem);
    }

    /// <summary>
    /// Retail Black Market unlock check (<c>SCUS_972.03 0x298800..0x2989CC</c> and <c>0x298A00..0x298A14</c>).
    /// </summary>
    public static bool IsRetailBlackMarketItemUnlocked(
        int itemId,
        Wild3World world,
        Func<int, bool>? hasGameFlag = null,
        int healBerryGardenCount = 0,
        int potionBerryGardenCount = 0,
        int reviveFruitGardenCount = 0)
    {
        bool HasFlag(int flag) => hasGameFlag is not null
            ? hasGameFlag(flag)
            : (flag >= 0 && flag < world.ValueCount && world[flag] != 0);

        switch (itemId)
        {
            case Wild3ItemIds.DragonFossil: // 0x8B (139)
            case Wild3ItemIds.WarpStar:     // 0x6A (106)
                return true;
            case Wild3ItemIds.ExFileKey:    // 0x61 (97): hidden once flag 0x79A is set
                return !HasFlag(ExFileKeyPurchasedFlag);
            case Wild3ItemIds.HealBerry:    // 0x00: Secret Garden Heal Berry crop == 100
                return healBerryGardenCount >= 100;
            case Wild3ItemIds.PotionBerry:  // 0x01: Secret Garden Potion Berry crop == 100
                return potionBerryGardenCount >= 100;
            case Wild3ItemIds.ReviveFruit:  // 0x03: Secret Garden Revive Fruit crop == 100
                return reviveFruitGardenCount >= 100;
            case Wild3ItemIds.GimelCoin:    // 0x18 (24): unlocked while holding Relic Coin (#25 / 0x19)
                return world.GetItemCount(Wild3ItemIds.RelicCoin) > 0;
            case Wild3ItemIds.GrowthEgg:    // 0x22 (34): unlocked when sum of Drifter 0..3 MaxMtc (+0x18A / 0x664A1A) >= 50 (SCUS_972.03 0x00298958..0x00298994)
            {
                int maxMtcSum = 0;
                for (int i = 0; i < Math.Min(4, world.Party.Count); i++)
                    maxMtcSum += world.Party[i].MaxMtc;
                return maxMtcSum >= 50;
            }
            case >= 0x25 and <= 0x2C:       // Status Ward Gears (#37..#44)
            case 0x2E:                      // Holy Grail (#46)
            case >= 0x30 and <= 0x37:       // Elemental Ward Rings (#48..#55)
                // SCUS_972.03 0x00298998..0x002989B0: strictly gated by sell-discovery flag (itemId + 0xF3B set at 0x0029940C).
                return HasFlag(itemId + BlackMarketGearFlagOffset);
            default:
                return false;
        }
    }

    /// <summary>
    /// Builds the exact retail Town Item Shop (<c>SCUS_972.03 0x002F1FF0</c>, <c>0x298690</c>), pricing items from
    /// <see cref="Wild3Executable.ItemRecords"/> and omitting <c>World Screen</c> (<c>#31</c>) once owned.
    /// </summary>
    public static Wild3Shop CreateRetailItemShop(Wild3Executable executable, Wild3World world)
    {
        bool hasDiscount = world.GetItemCount(0x9A) > 0;
        var entries = new List<Wild3ShopEntry>(executable.RetailItemShopIds.Count);
        foreach (int id in executable.RetailItemShopIds)
        {
            if (id < 0 || id >= executable.ItemRecords.Count) continue;
            if (id == WorldScreenItemId && world.GetItemCount(id) > 0) continue;
            entries.Add(new Wild3ShopEntry(id, Wild3Executable.EffectiveBuyPrice(executable.ItemRecords[id].Price, hasDiscount), RetailSellPrice(id, executable.ItemRecords)));
        }
        return new Wild3Shop(entries);
    }

    /// <summary>
    /// Builds the exact retail Black Market (<c>SCUS_972.03 0x002F2010</c>, <c>0x2989D0</c>), applying the 50x price
    /// markup (<c>0x298A80..0x298AA0</c>) and retail unlock filter (<c>0x298800</c>).
    /// </summary>
    public static Wild3Shop CreateRetailBlackMarket(
        Wild3Executable executable,
        Wild3World world,
        Func<int, bool>? hasGameFlag = null,
        int healBerryGardenCount = 0,
        int potionBerryGardenCount = 0,
        int reviveFruitGardenCount = 0)
    {
        bool hasDiscount = world.GetItemCount(0x9A) > 0;
        var entries = new List<Wild3ShopEntry>(executable.RetailBlackMarketIds.Count);
        foreach (int id in executable.RetailBlackMarketIds)
        {
            if (id < 0 || id >= executable.ItemRecords.Count) continue;
            if (!IsRetailBlackMarketItemUnlocked(id, world, hasGameFlag, healBerryGardenCount, potionBerryGardenCount, reviveFruitGardenCount))
                continue;
            entries.Add(new Wild3ShopEntry(id, RetailBlackMarketPrice(executable.ItemRecords[id].Price, hasDiscount), RetailSellPrice(id, executable.ItemRecords)));
        }
        return new Wild3Shop(entries);
    }

    /// <summary>
    /// Builds the exact retail Shop Sell inventory list (<c>SCUS_972.03 0x00298B70..0x00298C60</c>):
    /// iterates the player's held 256-slot inventory, excluding items with <c>Price &lt;= 0</c>, <c>#106 Warp Star</c>,
    /// and <c>#139 Dragon Fossil</c>, priced at raw <c>Price / 2</c> (unaffected by the <c>#154</c> buy discount).
    /// </summary>
    public static Wild3Shop CreateRetailSellInventory(Wild3Executable executable, Wild3World world) =>
        CreateRetailSellInventory(executable.ItemRecords, world);

    /// <summary>Builds the exact retail Shop Sell inventory list from <paramref name="items"/> (<c>SCUS_972.03 0x00298B70..0x00298C60</c>).</summary>
    public static Wild3Shop CreateRetailSellInventory(IReadOnlyList<Wild3ItemRecord> items, Wild3World world)
    {
        List<int> held = world.GetSortedHeldItemIds(items.Count, items);
        var entries = new List<Wild3ShopEntry>(held.Count);
        foreach (int id in held)
        {
            if (!IsRetailSellable(id, items)) continue;
            int rawPrice = items[id].Price;
            entries.Add(new Wild3ShopEntry(id, rawPrice, RetailSellPrice(id, items)));
        }
        return new Wild3Shop(entries);
    }

    /// <summary>Standard Filgaia frontier town item shop stock (Heal Berry, Potion Berry, Revive Fruit, Antidote, Gimel Coin).</summary>
    public static Wild3Shop CreateDefaultTownShop(IReadOnlyList<Wild3ItemRecord>? items = null, bool hasDiscountItem = false) =>
        items is { Count: > 0 }
            ? FromRetailItemIds([Wild3ItemIds.HealBerry, Wild3ItemIds.PotionBerry, Wild3ItemIds.ReviveFruit, Wild3ItemIds.Antidote, Wild3ItemIds.GimelCoin], items, hasDiscountItem)
            : new([
                new Wild3ShopEntry(Wild3ItemIds.HealBerry, 50),
                new Wild3ShopEntry(Wild3ItemIds.PotionBerry, 200),
                new Wild3ShopEntry(Wild3ItemIds.ReviveFruit, 150),
                new Wild3ShopEntry(Wild3ItemIds.Antidote, 40),
                new Wild3ShopEntry(Wild3ItemIds.GimelCoin, 500),
            ]);

    /// <summary>Filgaia Black Market stock (Full Carrot, Lucky Card, Gella Card, Nectar, Ambrosia).</summary>
    public static Wild3Shop CreateBlackMarketShop(IReadOnlyList<Wild3ItemRecord>? items = null, bool hasDiscountItem = false) =>
        items is { Count: > 0 }
            ? FromRetailItemIds([Wild3ItemIds.FullCarrot, Wild3ItemIds.LuckyCard, Wild3ItemIds.GellaCard, Wild3ItemIds.Nectar, Wild3ItemIds.Ambrosia], items, hasDiscountItem)
            : new([
                new Wild3ShopEntry(Wild3ItemIds.FullCarrot, 800),
                new Wild3ShopEntry(Wild3ItemIds.LuckyCard, 1200),
                new Wild3ShopEntry(Wild3ItemIds.GellaCard, 1200),
                new Wild3ShopEntry(Wild3ItemIds.Nectar, 600),
                new Wild3ShopEntry(Wild3ItemIds.Ambrosia, 2500),
            ]);

    /// <summary>Filgaia Gear &amp; Accessory shop stock (Moonstone, Weather Vane, Goddess Idol, Sheriff Star).</summary>
    public static Wild3Shop CreateGearShop(IReadOnlyList<Wild3ItemRecord>? items = null, bool hasDiscountItem = false) =>
        items is { Count: > 0 }
            ? FromRetailItemIds([Wild3ItemIds.Moonstone, Wild3ItemIds.WeatherVane, Wild3ItemIds.GoddessIdol, Wild3ItemIds.SheriffStar], items, hasDiscountItem)
            : new([
                new Wild3ShopEntry(Wild3ItemIds.Moonstone, 900),
                new Wild3ShopEntry(Wild3ItemIds.WeatherVane, 1100),
                new Wild3ShopEntry(Wild3ItemIds.GoddessIdol, 2200),
                new Wild3ShopEntry(Wild3ItemIds.SheriffStar, 5000),
            ]);

    /// <summary>Filgaia Remedy &amp; Explorer shop stock (all status cures, Seed Powder, Exodus Orb, Teleport Orb).</summary>
    public static Wild3Shop CreateStatusRemedyShop(IReadOnlyList<Wild3ItemRecord>? items = null, bool hasDiscountItem = false) =>
        items is { Count: > 0 }
            ? FromRetailItemIds([Wild3ItemIds.Antidote, Wild3ItemIds.Medicine, Wild3ItemIds.PixieDust, Wild3ItemIds.Pinwheel, Wild3ItemIds.ToyHammer, Wild3ItemIds.PeppyAcorn, Wild3ItemIds.BreathMint, Wild3ItemIds.Magicleanser, Wild3ItemIds.SeedPowder, Wild3ItemIds.ExodusOrb, Wild3ItemIds.TeleportOrb], items, hasDiscountItem)
            : new([
                new Wild3ShopEntry(Wild3ItemIds.Antidote, 40),
                new Wild3ShopEntry(Wild3ItemIds.Medicine, 40),
                new Wild3ShopEntry(Wild3ItemIds.PixieDust, 40),
                new Wild3ShopEntry(Wild3ItemIds.Pinwheel, 40),
                new Wild3ShopEntry(Wild3ItemIds.ToyHammer, 40),
                new Wild3ShopEntry(Wild3ItemIds.PeppyAcorn, 40),
                new Wild3ShopEntry(Wild3ItemIds.BreathMint, 40),
                new Wild3ShopEntry(Wild3ItemIds.Magicleanser, 120),
                new Wild3ShopEntry(Wild3ItemIds.SeedPowder, 100),
                new Wild3ShopEntry(Wild3ItemIds.ExodusOrb, 150),
                new Wild3ShopEntry(Wild3ItemIds.TeleportOrb, 150),
            ]);

    private static bool IsOneTimeUniqueShopItem(int itemId) =>
        itemId is WorldScreenItemId or Wild3ItemIds.ExFileKey;

    private static bool IsOneTimeUniqueItemAlreadyOwned(Wild3World world, int itemId) => itemId switch
    {
        WorldScreenItemId => world.GetItemCount(WorldScreenItemId) > 0,
        Wild3ItemIds.ExFileKey => ExFileKeyPurchasedFlag < world.ValueCount && world[ExFileKeyPurchasedFlag] != 0,
        _ => false,
    };

    /// <summary>Buys <paramref name="quantity"/> units of <paramref name="stockIndex"/> into <paramref name="world"/>.</summary>
    public bool Buy(Wild3World world, int stockIndex, int quantity = 1)
    {
        if (quantity <= 0 || stockIndex < 0 || stockIndex >= Stock.Count) return false;
        Wild3ShopEntry entry = Stock[stockIndex];
        if (entry.ItemId < 0 || entry.ItemId >= Wild3Catalog.ItemCount || entry.BuyPrice < 0) return false;
        if (IsOneTimeUniqueShopItem(entry.ItemId) && (quantity > 1 || IsOneTimeUniqueItemAlreadyOwned(world, entry.ItemId)))
            return false;
        int current = world.GetItemCount(entry.ItemId);
        if (current + quantity > 99) return false;
        long totalCost = (long)entry.BuyPrice * quantity;
        if (world.Gella < totalCost) return false;
        world.Gella -= (int)totalCost;
        world.SetItemCount(entry.ItemId, current + quantity);
        if (entry.ItemId == Wild3ItemIds.ExFileKey)
        {
            // SCUS_972.03 0x002992B4..0x00299334: buying Black Market EX File Key adds Item #97 (0x18D3C0, counted in TotalExFileKeys)
            // and sets both Flag 1969 (0x7B1) & Flag 1946 (0x79A) without double-counting into legacy ExFileKeys.
            if (ExFileKeyAcquiredFlag < world.ValueCount)
                world[ExFileKeyAcquiredFlag] = 1;
            if (ExFileKeyPurchasedFlag < world.ValueCount)
                world[ExFileKeyPurchasedFlag] = 1;
        }
        return true;
    }

    /// <summary>Returns the maximum number of units of <paramref name="stockIndex"/> the player can currently buy (capped by Gella, 99-stack limit, and 1-copy unique shop items).</summary>
    public int MaxBuyable(Wild3World world, int stockIndex)
    {
        if (stockIndex < 0 || stockIndex >= Stock.Count) return 0;
        Wild3ShopEntry entry = Stock[stockIndex];
        if (entry.ItemId < 0 || entry.ItemId >= Wild3Catalog.ItemCount || entry.BuyPrice < 0) return 0;
        if (IsOneTimeUniqueShopItem(entry.ItemId))
        {
            if (IsOneTimeUniqueItemAlreadyOwned(world, entry.ItemId)) return 0;
            return entry.BuyPrice <= 0 || world.Gella >= entry.BuyPrice ? 1 : 0;
        }
        int room = Math.Max(0, 99 - world.GetItemCount(entry.ItemId));
        if (entry.BuyPrice <= 0) return room;
        return Math.Min(room, world.Gella / entry.BuyPrice);
    }

    /// <summary>
    /// Retail item sellability check (<c>SCUS_972.03</c> <c>0x00298BA0..0x00298C04</c>):
    /// rejects items with <c>Price &lt;= 0</c>, <c>Warp Star</c> (#106), and <c>Dragon Fossil</c> (#139).
    /// </summary>
    public static bool IsRetailSellable(int itemId, IReadOnlyList<Wild3ItemRecord> items)
    {
        if (itemId < 0 || itemId >= items.Count) return false;
        if (itemId == Wild3ItemIds.WarpStar || itemId == Wild3ItemIds.DragonFossil) return false;
        return items[itemId].Price > 0;
    }

    /// <summary>
    /// Retail item sell price (<c>SCUS_972.03</c> <c>0x00298C18..0x00298C38</c>):
    /// <c>Price / 2</c> from <c>0x002E7A88</c> (unaffected by the 50% buy discount), or <c>0</c> if unsellable.
    /// </summary>
    public static int RetailSellPrice(int itemId, IReadOnlyList<Wild3ItemRecord> items) =>
        IsRetailSellable(itemId, items) ? items[itemId].Price / 2 : 0;

    /// <summary>
    /// Returns the maximum number of units of <paramref name="itemId"/> the player can currently sell
    /// (<c>SCUS_972.03 0x002990E0..0x00299144</c>): capped by held stock, 99, and <c>(9_999_999 - Gella) / sellPrice</c>
    /// so retail shops never destroy items above the 9,999,999 Gella cap.
    /// </summary>
    public int MaxSellable(Wild3World world, int itemId, IReadOnlyList<Wild3ItemRecord>? items = null)
    {
        int owned = world.GetItemCount(itemId);
        if (owned <= 0) return 0;
        int unitPrice;
        if (items is { Count: > 0 })
        {
            if (!IsRetailSellable(itemId, items)) return 0;
            unitPrice = RetailSellPrice(itemId, items);
        }
        else
        {
            unitPrice = 25;
            foreach (Wild3ShopEntry entry in Stock)
                if (entry.ItemId == itemId) { unitPrice = entry.SellPrice; break; }
        }
        int cappedOwned = Math.Min(owned, 99);
        if (unitPrice <= 0) return cappedOwned;
        int gellaRoom = Math.Max(0, Wild3EventVm.MaxGella - world.Gella);
        return Math.Min(cappedOwned, gellaRoom / unitPrice);
    }

    /// <summary>
    /// Sells <paramref name="quantity"/> units of <paramref name="itemId"/> from <paramref name="world"/> at retail half price.
    /// When <paramref name="items"/> (<c>SCUS_972.03</c> <c>0x002E7A88</c>) is supplied, enforces retail sellability,
    /// exact <c>Price / 2</c>, and the retail <c>9,999,999</c> Gella cap (<c>0x002990E0..0x00299144</c>).
    /// </summary>
    public int Sell(Wild3World world, int itemId, int quantity = 1, IReadOnlyList<Wild3ItemRecord>? items = null)
    {
        if (quantity <= 0) return 0;
        int current = world.GetItemCount(itemId);
        if (current < quantity) return 0;
        int unitPrice;
        if (items is { Count: > 0 })
        {
            if (!IsRetailSellable(itemId, items)) return 0;
            unitPrice = RetailSellPrice(itemId, items);
        }
        else
        {
            unitPrice = 25;
            foreach (Wild3ShopEntry entry in Stock)
                if (entry.ItemId == itemId) { unitPrice = entry.SellPrice; break; }
        }
        long earned = (long)unitPrice * quantity;
        int remaining = current - quantity;
        world.SetItemCount(itemId, remaining);
        int equippedCopies = 0;
        foreach (Wild3PartyMember m in world.Party)
        {
            if (m.EquippedGearId == itemId && ++equippedCopies > remaining)
                m.EquippedGearId = -1;
        }
        // SCUS_972.03 0x002993F4..0x00299414: selling any Ward Gear (#37..#55 / 0x25..0x37) sets Flag[itemId + 0xF3B]
        // so it permanently unlocks for repurchase in the Black Market.
        if (itemId is >= 0x25 and <= 0x37)
        {
            int bmFlag = itemId + BlackMarketGearFlagOffset;
            if (bmFlag < world.ValueCount)
                world[bmFlag] = 1;
        }
        int payout = (int)Math.Min(int.MaxValue, earned);
        world.AddGella(payout);
        return payout;
    }
}
