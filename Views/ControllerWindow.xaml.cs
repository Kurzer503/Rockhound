using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Rockhound.Models;
using Rockhound.Services;

namespace Rockhound.Views;

/// <summary>
/// The Controller panel - a separate, freely-movable window (NOT edge-docked
/// like ZERO's own Controller; Dirk's explicit ask) that IS the app's menu
/// for every color/text-size/hotkey/profile setting. It has no right-click
/// menu of its own - "the controller doesn't need a right click menu because
/// it IS a menu" - so Pin-to-Front and Lock-Position live as title-bar icon
/// buttons instead.
///
/// Every color/text-size field here is a WORKING COPY, edited freely and
/// only pushed into AppConfig (and applied to the live widget via a
/// close+relaunch) when Save is pressed - see SaveButton_Click's doc comment
/// for the exact named/blank branching Dirk specified. Loading a saved
/// profile (clicking a chip) or pressing Reset to Defaults both just refill
/// these working fields - neither one touches AppConfig or restarts
/// anything, so a profile can be loaded, tweaked, and either saved back
/// under the same name or abandoned by loading something else / closing the
/// Controller.
/// </summary>
public partial class ControllerWindow : Window
{
    // Starts true - WPF can raise Slider.ValueChanged synchronously out of
    // InitializeComponent() itself (Minimum/Maximum/Value all set in XAML),
    // before _textScale or _config would otherwise be ready. See ZERO's
    // ControllerWindow.xaml.cs for the same defensive pattern/reasoning.
    private bool _suppressSliderEvents = true;

    private readonly AppConfig _config;
    private readonly HotkeyService _hotkeyService;

    // Working copies of every Controller-editable value - see class doc
    // comment above for why these are separate from _config's own fields.
    private string _gradientColor = OreDataService.DefaultGradientColor;
    private string _rocColor = OreDataService.DefaultCategoryColors["ROC Mineables"];
    private string _fpsColor = OreDataService.DefaultCategoryColors["FPS Mineables"];
    private string _salvageColor = OreDataService.DefaultCategoryColors["Salvage"];
    private string _priceColor = OreDataService.DefaultPriceColor;
    private double _textScale = OreDataService.DefaultTextScale;

    public ControllerWindow(AppConfig config, HotkeyService hotkeyService)
    {
        // must be assigned before InitializeComponent() - see
        // _suppressSliderEvents's comment above.
        _config = config;
        _hotkeyService = hotkeyService;
        InitializeComponent();

        LoadWorkingStateFromConfig();
        RefreshHotkeyLabels();
        RefreshProfileChips();
        RestorePosition();
        ApplyPinLockVisualState();
    }

    // ================================================================
    // Show/Hide - called from App.xaml.cs on the Controller hotkey
    // ================================================================

    public void ShowController()
    {
        Show();
        Activate();
    }

    public void HideController() => Hide();

    // ================================================================
    // Position / title-bar drag / Pin / Lock
    // ================================================================

    private void RestorePosition()
    {
        if (_config.ControllerLeft.HasValue && _config.ControllerTop.HasValue)
        {
            Left = _config.ControllerLeft.Value;
            Top = _config.ControllerTop.Value;
        }
        else
        {
            // First-ever launch: tuck it near the top-right of the work
            // area rather than landing at (0,0) - Width is a fixed 300 set
            // directly in XAML, so it's already known this early.
            var workArea = SystemParameters.WorkArea;
            Left = Math.Max(workArea.Left, workArea.Right - Width - 40);
            Top = workArea.Top + 40;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_config.ControllerLocked) return;

        // MouseLeftButtonDown bubbles up from the Pin/Lock icon Borders to
        // this title-bar Border too - without this guard, clicking either
        // icon would also kick off a DragMove() that immediately captures
        // the mouse and swallows the icon's own MouseLeftButtonUp toggle.
        if (e.OriginalSource is DependencyObject d &&
            (IsDescendantOf(d, PinIcon) || IsDescendantOf(d, LockIcon)))
        {
            return;
        }

        try { DragMove(); }
        catch (InvalidOperationException) { /* not currently in a left-button-down gesture; safe to ignore */ }

        // DragMove() blocks until the button is released, so Left/Top are
        // already the final post-drag values here.
        _config.ControllerLeft = Left;
        _config.ControllerTop = Top;
        ConfigService.Save(_config);
    }

    private static bool IsDescendantOf(DependencyObject? element, DependencyObject ancestor)
    {
        while (element != null)
        {
            if (ReferenceEquals(element, ancestor)) return true;
            element = VisualTreeHelper.GetParent(element);
        }
        return false;
    }

    private void PinIcon_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _config.ControllerPinnedToFront = !_config.ControllerPinnedToFront;
        ConfigService.Save(_config);
        ApplyPinLockVisualState();
    }

    private void LockIcon_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _config.ControllerLocked = !_config.ControllerLocked;
        ConfigService.Save(_config);
        ApplyPinLockVisualState();
    }

    private void ApplyPinLockVisualState()
    {
        var accent = (Brush)FindResource("AccentBrush");
        var inactiveBg = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        var inactiveBorder = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));

        PinIcon.Background = _config.ControllerPinnedToFront ? accent : inactiveBg;
        PinIcon.BorderBrush = _config.ControllerPinnedToFront ? accent : inactiveBorder;
        LockIcon.Background = _config.ControllerLocked ? accent : inactiveBg;
        LockIcon.BorderBrush = _config.ControllerLocked ? accent : inactiveBorder;

        // Pinned-to-front applies immediately, same spirit as the widget's
        // own "Pin to Front" menu item - no reason to make someone Save/
        // restart just to keep the panel visible while comparing colors
        // against the game.
        Topmost = _config.ControllerPinnedToFront;
    }

    private void ControllerWindow_Closing(object? sender, CancelEventArgs e)
    {
        _config.ControllerLeft = Left;
        _config.ControllerTop = Top;
        ConfigService.Save(_config);
    }

    // ================================================================
    // Hotkeys
    // ================================================================

    private void RefreshHotkeyLabels()
    {
        var ctrlKb = KeybindDefinition.FromConfigString(_config.ControllerKeybind);
        var widgetKb = KeybindDefinition.FromConfigString(_config.WidgetKeybind);
        ControllerKeybindText.Text = ctrlKb?.ToDisplayString() ?? "(unset)";
        WidgetKeybindText.Text = widgetKb?.ToDisplayString() ?? "(unset)";
    }

    private void ChangeControllerKeybindButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new KeybindCaptureWindow(KeybindCaptureWindow.KeybindTarget.Controller) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Result != null)
        {
            _config.ControllerKeybind = dlg.Result.ToConfigString();
            ConfigService.Save(_config);
            _hotkeyService.ControllerKeybind = dlg.Result;
            RefreshHotkeyLabels();
        }
    }

    private void ChangeWidgetKeybindButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new KeybindCaptureWindow(KeybindCaptureWindow.KeybindTarget.Widget) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Result != null)
        {
            _config.WidgetKeybind = dlg.Result.ToConfigString();
            ConfigService.Save(_config);
            _hotkeyService.WidgetKeybind = dlg.Result;
            RefreshHotkeyLabels();
        }
    }

    // ================================================================
    // Text size
    // ================================================================

    private void RefreshTextSizeControls()
    {
        _suppressSliderEvents = true;
        TextSizeSlider.Value = _textScale * 100.0;
        _suppressSliderEvents = false;
        TextSizePctLabel.Text = $"{(int)Math.Round(_textScale * 100.0)}%";
        // 13 matches TextSizePreview's own baseline FontSize in the XAML -
        // scaling from that same baseline keeps the live "ROCKHOUND" preview
        // an honest 1:1 stand-in for what MainWindow's ScaledFont(13) text
        // will actually look like after Save.
        TextSizePreview.FontSize = 13 * _textScale;
    }

    private void TextSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSliderEvents) return;
        _textScale = e.NewValue / 100.0;
        TextSizePctLabel.Text = $"{(int)Math.Round(e.NewValue)}%";
        TextSizePreview.FontSize = 13 * _textScale;
    }

    // ================================================================
    // Colors
    // ================================================================

    private void RefreshColorSwatches()
    {
        GradientSwatch.Background = HexBrush(_gradientColor);
        RocSwatch.Background = HexBrush(_rocColor);
        FpsSwatch.Background = HexBrush(_fpsColor);
        SalvageSwatch.Background = HexBrush(_salvageColor);
        PriceSwatch.Background = HexBrush(_priceColor);

        var target = (Color)ColorConverter.ConvertFromString(_gradientColor);
        GradientBar.Background = new LinearGradientBrush(Colors.White, target, new Point(0, 0), new Point(1, 0));
    }

    private static Brush HexBrush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    private void GradientSwatch_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var picked = PickColor(_gradientColor);
        if (picked != null) { _gradientColor = picked; RefreshColorSwatches(); }
    }

    private void RocSwatch_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var picked = PickColor(_rocColor);
        if (picked != null) { _rocColor = picked; RefreshColorSwatches(); }
    }

    private void FpsSwatch_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var picked = PickColor(_fpsColor);
        if (picked != null) { _fpsColor = picked; RefreshColorSwatches(); }
    }

    private void SalvageSwatch_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var picked = PickColor(_salvageColor);
        if (picked != null) { _salvageColor = picked; RefreshColorSwatches(); }
    }

    private void PriceSwatch_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var picked = PickColor(_priceColor);
        if (picked != null) { _priceColor = picked; RefreshColorSwatches(); }
    }

    /// <summary>
    /// Native Windows color picker (basic swatches + custom slider), same
    /// ColorDialog/FullOpen pattern as ZERO's own PickColor. Rockhound.csproj
    /// removes the ImplicitUsings entries for System.Windows.Forms and
    /// System.Drawing (both would otherwise collide with System.Windows'
    /// own Application/Color/Point/etc.), so both are fully qualified here.
    /// </summary>
    private static string? PickColor(string currentHex)
    {
        var current = (Color)ColorConverter.ConvertFromString(currentHex);
        using var dlg = new System.Windows.Forms.ColorDialog
        {
            Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
            FullOpen = true,
        };
        return dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK
            ? $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}"
            : null;
    }

    // ================================================================
    // Profiles
    // ================================================================

    private void LoadWorkingStateFromConfig()
    {
        _gradientColor = _config.OreGradientColor;
        _rocColor = _config.RocColor;
        _fpsColor = _config.FpsColor;
        _salvageColor = _config.SalvageColor;
        _priceColor = _config.PriceColor;
        _textScale = _config.TextScale;
        ProfileNameBox.Text = "";
        RefreshColorSwatches();
        RefreshTextSizeControls();
    }

    private void LoadWorkingStateFromProfile(ThemeProfile profile)
    {
        _gradientColor = profile.OreGradientColor;
        _rocColor = profile.RocColor;
        _fpsColor = profile.FpsColor;
        _salvageColor = profile.SalvageColor;
        _priceColor = profile.PriceColor;
        _textScale = profile.TextScale;
        RefreshColorSwatches();
        RefreshTextSizeControls();
    }

    private void RefreshProfileChips()
    {
        ProfileChipsList.Items.Clear();

        if (_config.SavedProfiles.Count == 0)
        {
            ProfileChipsList.Items.Add(new TextBlock
            {
                Text = "No saved profiles yet.",
                FontSize = 10,
                FontStyle = FontStyles.Italic,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(2, 4, 2, 4),
            });
            return;
        }

        foreach (var profile in _config.SavedProfiles)
        {
            var chip = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x25)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2C, 0x2F, 0x36)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 5, 7, 5),
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = Cursors.Hand,
                Tag = profile.Name,
            };

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var nameText = new TextBlock
            {
                Text = profile.Name,
                FontSize = 10.5,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(nameText, 0);

            var delText = new TextBlock
            {
                Text = "✕",
                FontSize = 11,
                Foreground = (Brush)FindResource("TextDimBrush"),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Tag = profile.Name,
            };
            delText.MouseLeftButtonDown += ProfileDelete_MouseLeftButtonDown;
            Grid.SetColumn(delText, 1);

            row.Children.Add(nameText);
            row.Children.Add(delText);
            chip.Child = row;
            chip.MouseLeftButtonDown += ProfileChip_MouseLeftButtonDown;

            ProfileChipsList.Items.Add(chip);
        }
    }

    /// <summary>
    /// "Load" - populates the working fields (and the name box, so Save
    /// naturally overwrites this same profile if nothing else changes)
    /// without applying anything to the live widget. Dirk: "I think it
    /// should load the profile in the controller so you can see the
    /// setting just in case you want to tweak your saved profile."
    /// </summary>
    private void ProfileChip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not string profileName) return;
        var profile = _config.SavedProfiles.FirstOrDefault(p => p.Name == profileName);
        if (profile == null) return;

        LoadWorkingStateFromProfile(profile);
        ProfileNameBox.Text = profile.Name;
    }

    private void ProfileDelete_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // stop the click bubbling up to the chip's own load handler
        if (sender is not FrameworkElement fe || fe.Tag is not string profileName) return;

        _config.SavedProfiles.RemoveAll(p => p.Name == profileName);
        ConfigService.Save(_config);
        RefreshProfileChips();
    }

    private void ProfileNameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ProfileNamePlaceholder.Visibility = string.IsNullOrEmpty(ProfileNameBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    /// <summary>
    /// Save: named vs. blank branch exactly as Dirk specified - "if there's
    /// a name in the save file name area it should overwrite that file to
    /// make the changes, if there's no name in the custom file text box
    /// then it just changes the active widget." Either way the working
    /// colors/text size become the live theme via a close+relaunch (see
    /// RestartApp) - only whether a SavedProfiles entry gets written/
    /// overwritten differs.
    /// </summary>
    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var name = ProfileNameBox.Text.Trim();
        if (!string.IsNullOrEmpty(name))
        {
            var existing = _config.SavedProfiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.OreGradientColor = _gradientColor;
                existing.RocColor = _rocColor;
                existing.FpsColor = _fpsColor;
                existing.SalvageColor = _salvageColor;
                existing.PriceColor = _priceColor;
                existing.TextScale = _textScale;
            }
            else
            {
                _config.SavedProfiles.Add(new ThemeProfile
                {
                    Name = name,
                    OreGradientColor = _gradientColor,
                    RocColor = _rocColor,
                    FpsColor = _fpsColor,
                    SalvageColor = _salvageColor,
                    PriceColor = _priceColor,
                    TextScale = _textScale,
                });
            }
        }

        _config.OreGradientColor = _gradientColor;
        _config.RocColor = _rocColor;
        _config.FpsColor = _fpsColor;
        _config.SalvageColor = _salvageColor;
        _config.PriceColor = _priceColor;
        _config.TextScale = _textScale;
        _config.ControllerLeft = Left;
        _config.ControllerTop = Top;
        ConfigService.Save(_config);

        RestartApp();
    }

    /// <summary>
    /// Reset to Defaults behaves exactly like Load - refills the working
    /// fields (from OreDataService's Default* constants/dict, not any
    /// profile) and clears the name box, but does NOT apply or restart.
    /// Dirk confirmed this explicitly ("yes on the default thing") after
    /// asking for a way back to stock settings.
    /// </summary>
    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        _gradientColor = OreDataService.DefaultGradientColor;
        _rocColor = OreDataService.DefaultCategoryColors["ROC Mineables"];
        _fpsColor = OreDataService.DefaultCategoryColors["FPS Mineables"];
        _salvageColor = OreDataService.DefaultCategoryColors["Salvage"];
        _priceColor = OreDataService.DefaultPriceColor;
        _textScale = OreDataService.DefaultTextScale;

        ProfileNameBox.Text = "";
        RefreshColorSwatches();
        RefreshTextSizeControls();
    }

    // ================================================================
    // Exit
    // ================================================================

    private void ExitButton_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    /// <summary>
    /// Relaunches the same exe and shuts the current instance down - the
    /// mechanism behind Save's "closes Rockhound and reopens it to load the
    /// new colors" behavior. Uses the actual running exe's path (not a
    /// hardcoded name) so this keeps working across the RockHopper.exe -&gt;
    /// Rockhound.exe transition the same way UpdateService's own relaunch
    /// step does.
    /// </summary>
    private static void RestartApp()
    {
        try
        {
            var exePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(exePath))
                Process.Start(exePath);
        }
        catch (Exception ex)
        {
            LogService.Error("ControllerWindow: failed to relaunch after Save.", ex);
        }

        Application.Current.Shutdown();
    }
}
