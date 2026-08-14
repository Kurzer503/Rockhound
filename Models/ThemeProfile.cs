namespace Rockhound.Models;

/// <summary>
/// One saved Controller theme - a named snapshot of every color/size choice
/// the Controller can set, all bundled together so loading a profile brings
/// back the whole look in one click rather than five separate settings.
///
/// Ships with five manufacturer-inspired starter profiles (see
/// OreDataService.DefaultProfiles) seeded into a brand-new config.json on
/// first run - Dirk's explicit ask, based on Star Citizen manufacturer
/// aesthetics (RSI/Drake/MISC/Argo/Greycat). These are NOT pulled from any
/// official brand-color chart (none could be found) - they're informed
/// starting points, meant to be loaded and fine-tuned with the color picker
/// like any other profile, not treated as canon.
/// </summary>
public sealed class ThemeProfile
{
    public string Name { get; set; } = "";

    // Ore tier gradient: every tier's actual displayed color is computed at
    // render time as a point along white -> this color (see
    // OreDataService.GetTierColor) - only the target end is stored.
    public string OreGradientColor { get; set; } = "#3987e5";

    public string RocColor { get; set; } = "#008300";
    public string FpsColor { get; set; } = "#9085e9";
    public string SalvageColor { get; set; } = "#e66767";

    public string PriceColor { get; set; } = "#5C6569";

    // 1.0 = the current (already 20%-bumped) baseline sizes baked into
    // MainWindow.xaml/.cs - see MainWindow.xaml.cs's ScaledFont helper.
    public double TextScale { get; set; } = 1.0;
}
