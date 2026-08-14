using System;
using System.IO;
using System.Text.Json;
using Rockhound.Models;

namespace Rockhound.Services;

/// <summary>
/// Loads/saves config.json next to the exe. Same best-effort pattern as
/// the rest of the family - never throws out to the caller; a missing or
/// corrupt config.json just falls back to defaults rather than crashing
/// startup.
/// </summary>
public static class ConfigService
{
    private static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "config.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (config != null)
                {
                    LogService.Info("Loaded config.json.");
                    return config;
                }
            }
        }
        catch (Exception ex)
        {
            LogService.Error("Failed to load config.json - falling back to defaults", ex);
        }

        LogService.Info("No usable config.json found - starting with defaults.");
        var fresh = new AppConfig();
        // Seed the manufacturer starter themes ONLY on a genuine first run
        // (no config.json existed at all) - never re-added later just
        // because someone deleted all their saved profiles on purpose.
        fresh.SavedProfiles.AddRange(OreDataService.DefaultProfiles);
        return fresh;
    }

    public static void Save(AppConfig config)
    {
        try
        {
            var json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(ConfigPath, json);
        }
        catch (Exception ex)
        {
            LogService.Error("Failed to save config.json", ex);
        }
    }
}
