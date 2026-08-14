using System;
using System.Collections.Generic;
using System.Linq;
using Rockhound.Models;

namespace Rockhound.Services;

/// <summary>
/// Single source of truth for all 26 ores + 3 flat scan categories: the
/// scan-signature multiplier chains (fixed game constants, transcribed by
/// hand off real screenshots of scmdb.net's Scan Signature Identifier,
/// cross-checked against a second independent source - see
/// RockhoundHandoff.txt for the full provenance), tier color math, and
/// starting prices (aUEC/SCU snapshot pulled from UEX/uverse.space at build
/// time - see PriceRefreshService for which of these 26 actually update
/// live).
/// </summary>
public static class OreDataService
{
    // v1.1.0: tier colors are no longer a fixed 8-slot categorical palette -
    // Dirk asked for a single customizable white -> [your color] gradient
    // instead, so the ore's own tier rank decides where it falls on that
    // scale (GetTierColor below), and the actual target color comes from
    // AppConfig.OreGradientColor / whichever ThemeProfile is active. Category
    // colors (ROC/FPS/Salvage) stayed independent per-category colors as
    // before, per Dirk's explicit call, just now customizable too instead of
    // fixed - see AppConfig's RocColor/FpsColor/SalvageColor.

    // Best -> worst, fixed order (also the order tiers list in the right-click menu).
    public static readonly string[] TierOrder = { "Legendary", "Epic", "Rare", "Uncommon", "Common" };

    /// <summary>
    /// Where a given tier falls on the white -> gradientTargetHex scale -
    /// Legendary sits at the full target color, Common at pure white, the
    /// rest evenly spaced between. Dirk's framing: "the more [color] the ore
    /// name is, the more valuable the ore is." Unknown tier names fall back
    /// to the worst-tier (white) end rather than throwing.
    /// </summary>
    public static string GetTierColor(string tier, string gradientTargetHex)
    {
        int rank = Array.IndexOf(TierOrder, tier);
        if (rank < 0) rank = TierOrder.Length - 1;
        double t = TierOrder.Length <= 1 ? 1.0 : 1.0 - (double)rank / (TierOrder.Length - 1);
        return LerpHexColor("#FFFFFF", gradientTargetHex, t);
    }

    private static string LerpHexColor(string fromHex, string toHex, double t)
    {
        var (r1, g1, b1) = ParseHexRgb(fromHex);
        var (r2, g2, b2) = ParseHexRgb(toHex);
        byte r = (byte)Math.Round(r1 + (r2 - r1) * t);
        byte g = (byte)Math.Round(g1 + (g2 - g1) * t);
        byte b = (byte)Math.Round(b1 + (b2 - b1) * t);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static (int r, int g, int b) ParseHexRgb(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length == 8) hex = hex.Substring(2); // drop a leading AA if present (AARRGGBB)
        int r = Convert.ToInt32(hex.Substring(0, 2), 16);
        int g = Convert.ToInt32(hex.Substring(2, 2), 16);
        int b = Convert.ToInt32(hex.Substring(4, 2), 16);
        return (r, g, b);
    }

    /// <summary>
    /// Five manufacturer-inspired starter profiles, seeded into a brand-new
    /// config.json on first run only (see ConfigService.Load). NOT pulled
    /// from any official Star Citizen brand-color chart - none could be
    /// found - these are informed starting points based on each
    /// manufacturer's established aesthetic/lore, meant to be loaded into
    /// the Controller and adjusted with the color picker like any other
    /// profile. Category colors (ROC/FPS/Salvage) and the price color are
    /// left at the original defaults across all five - only the ore-tier
    /// gradient target varies per manufacturer, since that's the one color
    /// with actual research behind it (see conversation/handoff for sourcing).
    /// </summary>
    public static List<ThemeProfile> DefaultProfiles => new()
    {
        new ThemeProfile { Name = "RSI", OreGradientColor = "#3B7DD8", PriceColor = "#E8EDF2" },
        new ThemeProfile { Name = "Drake Interplanetary", OreGradientColor = "#D9A824", PriceColor = "#1A1A1A" },
        new ThemeProfile { Name = "MISC", OreGradientColor = "#2E9B5C", PriceColor = "#CFE8D9" },
        new ThemeProfile { Name = "Argo Astronautics", OreGradientColor = "#DD7A2E", PriceColor = "#F2E9DD" },
        new ThemeProfile { Name = "Greycat Industrial", OreGradientColor = "#8A8F5C", PriceColor = "#D8D6BE" },
    };

    // Display-only override for the menu's tier header text (GroupLabel in
    // MainWindow.xaml.cs's BuildContextMenu). "Legendary" stays the real
    // tier key everywhere else (GetTierColor, OreEntry.Tier, TierOrder) -
    // only the header text Dirk sees says "LEGEND" instead. Any tier not
    // listed here just displays as its own name, unchanged.
    public static readonly Dictionary<string, string> TierDisplayNames = new()
    {
        ["Legendary"] = "Legend",
    };

    public static List<OreEntry> SeedOres() => new()
    {
        new OreEntry
        {
            Name = "Quantainium", Tier = "Legendary",
            Values = new List<int> { 3170, 6340 },
            PriceAuecPerScu = 147556,
        },
        new OreEntry
        {
            Name = "Stileron", Tier = "Legendary",
            Values = new List<int> { 3185, 6370 },
            PriceAuecPerScu = 134068,
        },
        new OreEntry
        {
            Name = "Savrilium", Tier = "Legendary",
            Values = new List<int> { 3200, 6400 },
            PriceAuecPerScu = 121071,
        },
        new OreEntry
        {
            Name = "Ouratite", Tier = "Epic",
            Values = new List<int> { 3370, 6740, 10110 },
            PriceAuecPerScu = 45500,
        },
        new OreEntry
        {
            Name = "Riccite", Tier = "Epic",
            Values = new List<int> { 3385, 6770, 10155 },
            PriceAuecPerScu = 69051,
        },
        new OreEntry
        {
            Name = "Lindinium", Tier = "Epic",
            Values = new List<int> { 3400, 6800, 10200 },
            PriceAuecPerScu = 46394,
        },
        new OreEntry
        {
            Name = "Beryl", Tier = "Rare",
            Values = new List<int> { 3540, 7080, 10620, 14160 },
            PriceAuecPerScu = 19748,
        },
        new OreEntry
        {
            Name = "Taranite", Tier = "Rare",
            Values = new List<int> { 3555, 7110, 10665, 14220 },
            PriceAuecPerScu = 25306,
        },
        new OreEntry
        {
            Name = "Borase", Tier = "Rare",
            Values = new List<int> { 3570, 7140, 10710, 14280 },
            PriceAuecPerScu = 27517,
        },
        new OreEntry
        {
            Name = "Gold", Tier = "Rare",
            Values = new List<int> { 3585, 7170, 10755, 14340 },
            PriceAuecPerScu = 28304,
        },
        new OreEntry
        {
            Name = "Bexalite", Tier = "Rare",
            Values = new List<int> { 3600, 7200, 10800, 14400 },
            PriceAuecPerScu = 28551,
        },
        new OreEntry
        {
            Name = "Laranite", Tier = "Uncommon",
            Values = new List<int> { 3825, 7650, 11475, 15300, 19125 },
            PriceAuecPerScu = 8503,
        },
        new OreEntry
        {
            Name = "Aslarite", Tier = "Uncommon",
            Values = new List<int> { 3840, 7680, 11520, 15360, 19200 },
            PriceAuecPerScu = 5100,
        },
        new OreEntry
        {
            Name = "Titanium", Tier = "Uncommon",
            Values = new List<int> { 3855, 7710, 11565, 15420, 19275 },
            PriceAuecPerScu = 8167,
        },
        new OreEntry
        {
            Name = "Tungsten", Tier = "Uncommon",
            Values = new List<int> { 3870, 7740, 11610, 15480, 19350 },
            PriceAuecPerScu = 10385,
        },
        new OreEntry
        {
            Name = "Agricium", Tier = "Uncommon",
            Values = new List<int> { 3885, 7770, 11655, 15540, 19425 },
            PriceAuecPerScu = 9658,
        },
        new OreEntry
        {
            Name = "Torite", Tier = "Uncommon",
            Values = new List<int> { 3900, 7800, 11700, 15600, 19500 },
            PriceAuecPerScu = 8500,
        },
        new OreEntry
        {
            Name = "Hephaestanite", Tier = "Common",
            Values = new List<int> { 4180, 8360, 12540, 16720, 20900, 25080 },
            PriceAuecPerScu = 4631,
        },
        new OreEntry
        {
            Name = "Tin", Tier = "Common",
            Values = new List<int> { 4195, 8390, 12585, 16780, 20975, 25170 },
            PriceAuecPerScu = 3946,
        },
        new OreEntry
        {
            Name = "Quartz", Tier = "Common",
            Values = new List<int> { 4210, 8420, 12630, 16840, 21050, 25260 },
            PriceAuecPerScu = 4465,
        },
        new OreEntry
        {
            Name = "Corundum", Tier = "Common",
            Values = new List<int> { 4225, 8450, 12675, 16900, 21125, 25350 },
            PriceAuecPerScu = 3683,
        },
        new OreEntry
        {
            Name = "Copper", Tier = "Common",
            Values = new List<int> { 4240, 8480, 12720, 16960, 21200, 25440 },
            PriceAuecPerScu = 3736,
        },
        new OreEntry
        {
            Name = "Silicon", Tier = "Common",
            Values = new List<int> { 4255, 8510, 12765, 17020, 21275, 25530 },
            PriceAuecPerScu = 2421,
        },
        new OreEntry
        {
            Name = "Iron", Tier = "Common",
            Values = new List<int> { 4270, 8540, 12810, 17080, 21350, 25620 },
            PriceAuecPerScu = 3431,
        },
        new OreEntry
        {
            Name = "Aluminium", Tier = "Common",
            Values = new List<int> { 4285, 8570, 12855, 17140, 21425, 25710 },
            PriceAuecPerScu = 3599,
        },
        new OreEntry
        {
            Name = "Ice", Tier = "Common",
            Values = new List<int> { 4300, 8600, 12900, 17200, 21500, 25800 },
            PriceAuecPerScu = 636,
        },
    };

    public static List<OreCategory> SeedCategories() => new()
    {
        new OreCategory
        {
            Name = "ROC Mineables",
            Values = new List<int> { 4000, 8000, 12000, 16000, 20000, 24000, 28000 },
        },
        new OreCategory
        {
            Name = "FPS Mineables",
            Values = new List<int> { 3000, 6000, 9000, 12000, 15000, 18000, 21000, 24000, 27000, 30000 },
        },
        new OreCategory
        {
            Name = "Salvage",
            Values = new List<int> { 2000, 4000, 6000, 8000, 10000, 12000, 14000, 16000, 18000, 20000, 22000, 24000, 26000, 28000, 30000 },
        },
    };

    // Reset-to-defaults / seed reference only - live category colors come
    // from AppConfig (RocColor/FpsColor/SalvageColor) or the active
    // ThemeProfile, not from here. Keys match OreCategory.Name exactly.
    public static readonly Dictionary<string, string> DefaultCategoryColors = new()
    {
        ["ROC Mineables"] = "#008300",
        ["FPS Mineables"] = "#9085e9",
        ["Salvage"] = "#e66767",
    };

    // Reset-to-defaults reference for the other Controller-driven colors -
    // matches ThemeProfile's own field defaults and the original pre-1.1.0
    // hardcoded palette (Legendary's old fixed blue).
    public const string DefaultGradientColor = "#3987e5";
    public const string DefaultPriceColor = "#5C6569";
    public const double DefaultTextScale = 1.0;

    // Fixed display order for the right-click menu's CATEGORIES section.
    public static readonly string[] CategoryOrder = { "ROC Mineables", "FPS Mineables", "Salvage" };
    // The 18 ores UEX's public /commodities endpoint actually returns by
    // name (confirmed by hand, one live query, before this was written -
    // see RockhoundHandoff.txt). The other 8 (Stileron, Savrilium,
    // Ouratite, Riccite, Lindinium, Aslarite, Torite, Ice) aren't in that
    // endpoint at all - UEX either doesn't track them as a standalone
    // sellable commodity, or (Ice specifically) only tracks a DIFFERENT,
    // refined commodity ("Pressurized Ice") under that name. Those 8 stay
    // pinned to their baked-in snapshot price forever; PriceRefreshService
    // only ever touches the 18 listed here. MainWindow shows a small
    // marker next to the 8 static ones in the right-click menu so it's
    // never silently unclear which prices are live.
    public static readonly HashSet<string> LiveUpdatableOreNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Quantainium", "Beryl", "Taranite", "Borase", "Gold", "Bexalite",
        "Laranite", "Titanium", "Tungsten", "Agricium",
        "Hephaestanite", "Tin", "Quartz", "Corundum", "Copper", "Silicon",
        "Iron", "Aluminium",
    };

    public enum QueryKind { Exact, Tolerance, Range }

    public sealed class ParsedQuery
    {
        public QueryKind Kind { get; init; }
        public double Min { get; init; }
        public double Max { get; init; }
        public double Target { get; init; }
    }

    public sealed class SearchHit
    {
        public required string Name { get; init; }
        public required string Color { get; init; }
        public int Value { get; init; }
        public int MultiplierIndex { get; init; } // 0-based (1x, 2x, ...)
    }

    /// <summary>
    /// Same three query forms as scmdb's own tool, and the same forms the
    /// HTML mockup's search box implemented: a bare number ("7770") is an
    /// exact match; "~7770" is +/-10% tolerance; "3000-4000" is an
    /// inclusive range. Returns null for anything that doesn't parse.
    /// </summary>
    public static ParsedQuery? ParseQuery(string raw)
    {
        var q = raw.Trim();
        if (q.Length == 0) return null;

        if (q.StartsWith('~'))
        {
            if (!double.TryParse(q[1..].Replace(",", ""), out var v)) return null;
            return new ParsedQuery { Kind = QueryKind.Tolerance, Min = v * 0.9, Max = v * 1.1, Target = v };
        }

        if (q.Contains('-'))
        {
            var parts = q.Split('-', 2);
            if (!double.TryParse(parts[0].Replace(",", ""), out var a)) return null;
            if (!double.TryParse(parts[1].Replace(",", ""), out var b)) return null;
            return new ParsedQuery { Kind = QueryKind.Range, Min = Math.Min(a, b), Max = Math.Max(a, b) };
        }

        if (!double.TryParse(q.Replace(",", ""), out var exact)) return null;
        return new ParsedQuery { Kind = QueryKind.Exact, Min = exact, Max = exact, Target = exact };
    }

    /// <summary>
    /// Finds every ore/category value that matches a parsed query - a bare
    /// number can genuinely belong to more than one ore (e.g. 28,000 is both
    /// ROC Mineables' 7x and Salvage's 14x), and a tolerance/range query is
    /// even more likely to span several, so this returns all of them rather
    /// than silently picking one. Ordered closest-to-target first (ties keep
    /// tier/category iteration order), so an exact query's own value still
    /// sorts before nearby tolerance/range hits.
    /// </summary>
    // gradientColor / categoryColors reflect whatever's CURRENTLY active
    // (AppConfig, not any hardcoded palette) - search results use the exact
    // same colors as the tracked list and the right-click menu itself, so
    // color changes made in the Controller apply everywhere at once on
    // the next restart, not just some of these three places.
    public static List<SearchHit> FindMatches(
        ParsedQuery query,
        IEnumerable<OreEntry> ores,
        IEnumerable<OreCategory> categories,
        string gradientColor,
        IReadOnlyDictionary<string, string> categoryColors)
    {
        var hits = new List<(SearchHit Hit, double Dist)>();
        var anchor = query.Kind == QueryKind.Range ? (query.Min + query.Max) / 2.0 : query.Target;

        void Consider(string name, string color, List<int> values)
        {
            for (int i = 0; i < values.Count; i++)
            {
                var v = values[i];
                if (v < query.Min || v > query.Max) continue;
                var dist = Math.Abs(v - anchor);
                hits.Add((new SearchHit { Name = name, Color = color, Value = v, MultiplierIndex = i }, dist));
            }
        }

        foreach (var o in ores) Consider(o.Name, GetTierColor(o.Tier, gradientColor), o.Values);
        foreach (var c in categories)
        {
            var color = categoryColors.TryGetValue(c.Name, out var cc) ? cc : DefaultCategoryColors[c.Name];
            Consider(c.Name, color, c.Values);
        }

        return hits.OrderBy(h => h.Dist).Select(h => h.Hit).ToList();
    }
}
