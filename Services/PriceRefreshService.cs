using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Rockhound.Models;

namespace Rockhound.Services;

/// <summary>
/// Refreshes ore prices from UEX's public commodities API - confirmed
/// reachable with NO authentication/API key needed (verified by hand
/// against the real endpoint before this was written; see
/// RockhoundHandoff.txt). Runs once on startup and every 60 minutes after
/// that (Dirk's explicit ask), on a plain DispatcherTimer in MainWindow -
/// this class itself is just the HTTP call + JSON parse + apply, no timer
/// logic of its own.
///
/// Same best-effort philosophy as every other network-dependent service in
/// the family (UpdateService, GoonTrackerService, WeatherService): a failed
/// fetch just means "still showing the last known prices", never a crash
/// and never a user-facing error. Only the 18 ores in
/// OreDataService.LiveUpdatableOreNames ever actually change here - the
/// other 8 stay on their baked-in snapshot value forever, by design (see
/// that field's own doc comment for why).
/// </summary>
public static class PriceRefreshService
{
    private const string CommoditiesUrl = "https://api.uexcorp.uk/2.0/commodities";

    private static readonly HttpClient Http = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    static PriceRefreshService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("Rockhound-PriceRefresh");
    }

    /// <summary>
    /// Fetches the full commodities list and updates PriceAuecPerScu (and
    /// sets PriceIsLive = true) on every matching OreEntry, matched by name,
    /// case-insensitively. Returns how many ores were actually updated, or
    /// -1 on any failure (network, JSON shape, timeout) - the caller logs
    /// either way but never needs to do anything else with the result.
    /// </summary>
    public static async Task<int> RefreshAsync(List<OreEntry> ores)
    {
        try
        {
            var response = await Http.GetFromJsonAsync<UexResponse>(CommoditiesUrl);
            if (response?.Data == null)
            {
                LogService.Warn("PriceRefreshService: response had no data array.");
                return -1;
            }

            var byName = response.Data
                .Where(c => !string.IsNullOrWhiteSpace(c.Name))
                .GroupBy(c => c.Name!.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            int updated = 0;
            foreach (var ore in ores)
            {
                if (!OreDataService.LiveUpdatableOreNames.Contains(ore.Name)) continue;
                if (!byName.TryGetValue(ore.Name, out var commodity)) continue;
                if (commodity.PriceSell <= 0) continue;

                ore.PriceAuecPerScu = commodity.PriceSell;
                ore.PriceIsLive = true;
                updated++;
            }

            LogService.Info($"PriceRefreshService: updated {updated}/{OreDataService.LiveUpdatableOreNames.Count} live-tracked ores from UEX.");
            return updated;
        }
        catch (Exception ex)
        {
            LogService.Warn($"PriceRefreshService: refresh failed, keeping last known prices: {ex.Message}");
            return -1;
        }
    }

    private sealed class UexResponse
    {
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("data")] public List<UexCommodity>? Data { get; set; }
    }

    private sealed class UexCommodity
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("code")] public string? Code { get; set; }
        [JsonPropertyName("price_buy")] public double PriceBuy { get; set; }
        [JsonPropertyName("price_sell")] public double PriceSell { get; set; }
    }
}
