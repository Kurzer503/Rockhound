using System.Collections.Generic;

namespace Rockhound.Models;

/// <summary>
/// One named ore: its rarity tier, its fixed scan-signature values (the
/// numbers a handheld/ship scanner reads off a deposit at each yield
/// multiplier - these never change, they're a game constant, not market
/// data), and its current sell price in aUEC/SCU (this one DOES change -
/// see Services/PriceRefreshService.cs).
/// </summary>
public sealed class OreEntry
{
    public required string Name { get; init; }
    public required string Tier { get; init; }
    public required List<int> Values { get; init; }

    /// <summary>
    /// Current sell price, aUEC/SCU. Starts at the baked-in snapshot
    /// (OreDataService.SeedOres) and is live-updated by PriceRefreshService
    /// for the ores UEX's public commodities endpoint actually covers -
    /// see PriceRefreshService's own doc comment for exactly which 8 of the
    /// 26 ores never get past the snapshot value and why.
    /// </summary>
    public double PriceAuecPerScu { get; set; }

    /// <summary>
    /// True once PriceRefreshService has successfully matched this ore
    /// against a live UEX response at least once. False forever for the 8
    /// ores UEX doesn't track - MainWindow uses this to show a small
    /// marker next to those in the right-click menu so it's never silently
    /// unclear which prices are live vs. fixed.
    /// </summary>
    public bool PriceIsLive { get; set; }
}

/// <summary>
/// One of the three flat, non-tiered scan categories (ROC Mineables, FPS
/// Mineables, Salvage) - same shape as an ore for display purposes, but no
/// rarity tier and no price (these aren't individual sellable commodities).
/// </summary>
public sealed class OreCategory
{
    public required string Name { get; init; }
    public required List<int> Values { get; init; }
}
