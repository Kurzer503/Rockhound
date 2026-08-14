using System.Collections.Generic;

namespace Rockhound.Models;

/// <summary>
/// config.json shape, next to the exe - same ConfigService-backed pattern
/// as the rest of the family. Start-with-Windows is deliberately NOT a
/// field here - StartupService reads the real registry Run key live every
/// time, same reasoning as ZERO/TD-GRC-100's own StartupService, so the
/// menu checkbox can never drift out of sync with what Windows will
/// actually do on next boot.
/// </summary>
public sealed class AppConfig
{
    // ---- Controller-driven theme (v1.1.0) ----
    // These five mirror ThemeProfile's fields exactly - they're the
    // CURRENTLY ACTIVE theme (whatever the last Save applied), independent
    // of whether it happens to match a named entry in SavedProfiles or not.
    // Defaults match the original hardcoded palette so an existing install
    // upgrading from pre-Controller versions doesn't visually change until
    // someone actually opens the Controller.
    public string OreGradientColor { get; set; } = "#3987e5";
    public string RocColor { get; set; } = "#008300";
    public string FpsColor { get; set; } = "#9085e9";
    public string SalvageColor { get; set; } = "#e66767";
    public string PriceColor { get; set; } = "#5C6569";
    public double TextScale { get; set; } = 1.0;

    // Named profiles the Controller's Save/Load/Delete buttons manage.
    // Seeded with the manufacturer starter set on a brand-new config.json
    // only - see ConfigService.Load.
    public List<ThemeProfile> SavedProfiles { get; set; } = new();

    // Hotkeys - see Models/Keybind.cs's ToConfigString/FromConfigString for
    // the "Ctrl+Shift+X"-style format stored here. Defaults match ZERO's
    // own Tab/Ctrl+R pair, per Dirk's explicit ask.
    public string ControllerKeybind { get; set; } = "Tab";
    public string WidgetKeybind { get; set; } = "Ctrl+R";

    // Controller window's own position/pin/lock - independent of the
    // widget's own WindowLeft/WindowTop/LockPosition/AlwaysOnTop below, since
    // it's a separate movable window. PinnedToFront defaults true to match
    // the widget's own "always on top of the game" spirit - most people
    // customizing colors want the panel to stay visible while they compare
    // against the game, not get buried the moment they alt-tab.
    public double? ControllerLeft { get; set; }
    public double? ControllerTop { get; set; }
    public bool ControllerLocked { get; set; }
    public bool ControllerPinnedToFront { get; set; } = true;

    // Window position - null until the user has actually moved it once,
    // same "first launch centers itself" convention as the rest of the
    // family (see MainWindow's Window_Loaded).
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }

    // Window size. HasCustomSize stays false until the user actually drags
    // the resize grip at least once - before that the widget just sizes
    // itself naturally to its default/content, so a fresh install isn't
    // stuck at some arbitrary saved number. Once true, WindowWidth/Height
    // are a sticky, explicit choice restored on every future launch.
    public bool HasCustomSize { get; set; }
    public double WindowWidth { get; set; } = 480;
    public double WindowHeight { get; set; } = 390;

    // Which ores/categories are currently checked in the right-click menu
    // and therefore shown on the widget face. Names match OreEntry.Name /
    // OreCategory.Name exactly - see OreDataService.
    public List<string> TrackedNames { get; set; } = new();

    public bool GamingMode { get; set; }
    public bool AlwaysOnTop { get; set; }
    public bool LockPosition { get; set; }
}
