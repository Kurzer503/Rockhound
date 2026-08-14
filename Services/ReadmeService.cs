using System;
using System.IO;

namespace Rockhound.Services;

/// <summary>
/// Regenerates README.txt next to the exe on every launch, so it's always
/// current for whatever version is actually running. Content lives here,
/// in source, as the single source of truth - update the Content constant
/// below whenever it needs to change, same convention as the rest of the
/// family.
/// </summary>
public static class ReadmeService
{
    public static readonly string ReadmePath = Path.Combine(
        AppContext.BaseDirectory, "README.txt");

    private const string Content = @"ROCKHOUND - FUNCTION AND VERSION HISTORY
================================================================

	WHAT THIS IS:
		A small always-on-top overlay for identifying Star Citizen ore
		scan signatures while mining, plus a quick reference list for
		whichever ores you're currently hunting.

	FUNCTIONS:
		- Left click and drag the widget body to move it.
		- Right click for the menu: check ores/categories to track,
		  Select All / Clear All, Gaming Mode, Pin to Front, Start with
		  Windows, Lock Position, README, Exit.
		- Drag the right edge to resize width, the bottom edge to
		  resize height, or the bottom-right corner to resize both at
		  once. Can't go smaller than the default size; no real upper
		  limit. Starts centered on screen the first time you run it;
		  after that it remembers wherever you left it.

	CONTROLLER (new in 1.1.0):
		A separate, freely-movable panel for every color/text-size/
		hotkey/profile setting - it has no right-click menu of its own,
		because it IS the menu. Drag its title bar to move it; the pin
		icon keeps it on top of other windows, the lock icon stops it
		from being dragged by accident. Change ore tier color (a single
		Low -> High gradient), the three category colors (ROC/FPS/
		Salvage), the price color, and text size (80%-150%, with a live
		preview) here, then press Save - the app closes and reopens to
		apply the new look. Save a named profile to keep it for later;
		click a saved profile to load its settings back into the
		Controller for tweaking (loading does NOT apply anything until
		you press Save again). Ships with five manufacturer-inspired
		starter profiles (RSI, Drake Interplanetary, MISC, Argo
		Astronautics, Greycat Industrial) on first launch - informed
		starting points, not official brand colors.

	HOTKEYS (new in 1.1.0):
		Tab shows/hides the Controller panel; Ctrl+R shows/hides the
		Rockhound widget itself. Both are rebindable from the
		Controller's Hotkeys section. Note: Tab is not suppressed
		globally, so if you're typing in the widget's own search box
		when you press Tab, it'll do whatever Tab normally does there
		too, in addition to toggling the Controller.

	SEARCH:
		Type a scanned signature number into the search box at the top.
		- A plain number is an exact match (e.g. 7770)
		- ~number is +/-10% tolerance (e.g. ~7700)
		- min-max is an inclusive range (e.g. 3000-4000)
		Every ore/category whose scan value matches shows below the
		search box - the same number can genuinely belong to more than
		one (e.g. 28,000 is both ROC Mineables and Salvage), so all of
		them show, not just one. A CLEAR label appears on the right of
		the search box once you've typed something; click it to empty
		the box in one go.

	TRACKED LIST:
		Ores/categories checked in the right-click menu show on the
		widget body with all of their scan-signature values, colored by
		rarity tier/category. This list is separate from search -
		checking an ore here doesn't touch the search box, and vice
		versa.

	RIGHT-CLICK MENU OPTIONS:
		- Gaming Mode: drops the widget's background/border so only the
		  text and tracked values are visible over your game - handy
		  when you want the numbers without a panel in the way.
		- Pin to Front: keeps the widget above other windows.
		- Start with Windows: launches Rockhound automatically at
		  login (no admin rights needed, adds itself to your per-user
		  Windows startup entries - this doesn't require an installer).
		- Lock Position: stops the widget from being dragged by
		  accident. The right-click menu still works either way.
		- Updates are checked automatically on startup - no menu
		  action needed for it.

	PRICES:
		Ore prices shown in the right-click menu (aUEC/SCU) refresh
		automatically from UEX every 60 minutes and once on startup.
		A few rarer ores aren't tracked by UEX's public price feed and
		stay at a fixed snapshot value instead - those show a small *
		next to their price.

	CREDITS:
		Scan signature values transcribed from scmdb.net's Scan
		Signature Identifier. Prices from uexcorp.space and
		uverse.space.

------------------------------

1.1.0
  - Full rename release, published to the new github.com/Kurzer503/Rockhound
    repo (the exe itself is now Rockhound.exe). Added the Controller panel: a
    separate, freely-movable, pin/lockable window for customizing ore tier
    color (white -> your color gradient), the three category colors, the
    price color, and text size, with named save/load/delete profiles and
    five manufacturer-inspired starter profiles. Added rebindable hotkeys
    (Tab = show/hide Controller, Ctrl+R = show/hide widget, same defaults as
    ZERO). Removed "" UEX"" from every individual ore's price line (it
    collided visually with the digits) in favor of a single one-time ""UEX""
    tag next to the LEGEND header. The widget's tier legend is now a plain
    gradient bar instead of a dot per tier.
1.0.2
  - Bridge release, still built as RockHopper.exe, published to the OLD
    github.com/Kurzer503/RockHopper repo. Its only job: redirect auto-update
    to the new Rockhound repo/asset so existing installs transition
    automatically on their next update check, then get out of the way.
1.0.1
  - Tier header now reads ""LEGEND"" instead of ""LEGENDARY"". Live-priced
    ores now show ""UEX"" next to their price so it's clear where the
    number comes from; the few snapshot-only ores are unchanged (still
    just a * next to their price). Fixed a bug where SELECT ALL and CLEAR
    ALL in the right-click menu didn't do anything when clicked.
1.0.0
  - First real (compiled and tested) release. Right-click menu re-themed
    to match the rest of the widget - no more stray white system-chrome
    bar down the left edge. Resize reworked into three independent zones
    (right edge / bottom edge / corner) instead of a single corner grip,
    fixing a bug where dragging one edge resized both. Window now opens
    centered on screen the first time it runs. Search shows every
    matching ore/category instead of just the single closest one, dropped
    the X button in favor of a CLEAR label that only appears once you've
    typed something, and the result box now matches the search bar's
    width. Text sizes increased ~20% across the widget and menu for
    readability. Fixed a bug where Gaming Mode blocked dragging the
    widget everywhere except directly on top of visible text. Removed
    ""Check for Updates"" from the right-click menu - it already checks
    on every startup, so the menu entry was redundant.
0.1.0
  - First build. Right-click ore/category checklist with a persistent
    tracked list on the widget face. Reverse-lookup search (exact / ~10%
    tolerance / range) with its own temporary result display. Gaming Mode,
    Pin to Front, Start with Windows, and Lock Position. Corner drag-resize
    (bottom-right only), floor at the default size. Prices refresh from UEX
    every 60 minutes and on startup for the ores UEX tracks; the rest hold
    a fixed snapshot value.
";

    public static void WriteReadme()
    {
        try
        {
            File.WriteAllText(ReadmePath, Content);
        }
        catch (Exception ex)
        {
            LogService.Error("ReadmeService: failed to write README.txt", ex);
        }
    }

    public static void OpenReadme()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = ReadmePath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            LogService.Error("ReadmeService: failed to open README.txt", ex);
            System.Windows.MessageBox.Show(
                $"Couldn't open README.txt automatically. It should be here:\n{ReadmePath}",
                "Rockhound",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Information);
        }
    }
}
