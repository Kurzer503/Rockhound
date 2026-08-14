using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Rockhound.Models;
using Rockhound.Services;

namespace Rockhound
{
    public partial class MainWindow : Window
    {
        // Keep this in sync with Rockhound.csproj's <Version> and
        // ReadmeService's VERSION HISTORY entry - UpdateService compares
        // this exact string against GitHub release tags to decide whether
        // to self-update.
        private const string AppVersion = "1.1.0";

        // Default/floor size - MinWidth/MinHeight in XAML enforce the width
        // floor directly; DefaultHeight is used as the resize floor since
        // WPF has no per-instance MinHeight-after-SizeToContent equivalent
        // that's simple to express in XAML alone.
        private const double DefaultWidth = 480;
        private double _defaultHeight = 200; // recalculated once real content is laid out
        // Named to avoid hiding FrameworkElement.MaxWidth/MaxHeight (CS0108) -
        // these are resize-drag ceilings, not WPF's own layout constraints.
        private const double ResizeCeilingWidth = 1800;
        private const double ResizeCeilingHeight = 1200;

        private readonly AppConfig _config;
        private readonly List<OreEntry> _ores = OreDataService.SeedOres();
        private readonly List<OreCategory> _categories = OreDataService.SeedCategories();
        private readonly HashSet<string> _tracked = new(StringComparer.OrdinalIgnoreCase);

        // Active ROC/FPS/Salvage colors, keyed by OreCategory.Name - snapshotted
        // from _config once at startup (see Window_Loaded). Category colors only
        // ever change via the Controller's Save-triggered restart, so there's no
        // need to re-read _config on every menu build.
        private Dictionary<string, string> _categoryColors = new();

        private readonly DispatcherTimer _priceRefreshTimer = new() { Interval = TimeSpan.FromMinutes(60) };

        // Named ResizeAxis (not ResizeMode) to avoid hiding Window.ResizeMode (CS0108).
        private enum ResizeAxis { None, Width, Height, Both }
        private ResizeAxis _resizeMode = ResizeAxis.None;
        private bool _resizing;
        private Point _resizeStartPoint;
        private double _resizeStartWidth;
        private double _resizeStartHeight;

        // v1.1.0: config is loaded ONCE by App.xaml.cs and shared with the new
        // ControllerWindow - see App.xaml.cs's class doc comment for why a
        // second independent ConfigService.Load() here would risk one window's
        // Closing handler clobbering the other's unsaved changes.
        public MainWindow(AppConfig config)
        {
            _config = config;
            InitializeComponent();
        }

        // ================================================================
        // Startup / shutdown
        // ================================================================

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            foreach (var name in _config.TrackedNames)
                _tracked.Add(name);

            _categoryColors = new Dictionary<string, string>
            {
                ["ROC Mineables"] = _config.RocColor,
                ["FPS Mineables"] = _config.FpsColor,
                ["Salvage"] = _config.SalvageColor,
            };

            // v1.1.0 text-size scaling - the Controller's slider (80%-150%)
            // sets AppConfig.TextScale; ScaledFont() applies it everywhere a
            // FontSize used to be a bare literal. These four are the only
            // FontSize values that live directly in XAML rather than being
            // built in code (RenderTrackedList/RenderLegend/BuildContextMenu
            // etc. call ScaledFont() themselves) - apply once here, after
            // InitializeComponent has already created the named elements.
            TitleText.FontSize = ScaledFont(15.6);
            SearchInput.FontSize = ScaledFont(15.6);
            SearchPlaceholder.FontSize = ScaledFont(15.6);
            ClearButton.FontSize = ScaledFont(13.2);
            SearchNoMatch.FontSize = ScaledFont(13.2);
            PlaceholderText.FontSize = ScaledFont(13.2);
            FooterTrackedText.FontSize = ScaledFont(12.6);
            VersionText.FontSize = ScaledFont(12.6);

            // Position: restore if we've got one, otherwise let WPF's own
            // CenterScreen placement (set below, before this runs) stand -
            // simpler than the multi-monitor-aware centering some of the
            // other widgets do (System.Windows.Forms.Screen), a deliberate
            // deliberate simplification, not a bug. See RockhoundHandoff.txt.
            if (_config.WindowLeft.HasValue && _config.WindowTop.HasValue)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = _config.WindowLeft.Value;
                Top = _config.WindowTop.Value;
            }

            RenderLegend();
            RenderTrackedList();
            ApplyGamingMode();
            Topmost = _config.AlwaysOnTop;

            // Capture the natural (nothing-unusual) height as the resize
            // floor. Window_Loaded already fires after WPF's first layout
            // pass, so a synchronous UpdateLayout() here is enough to make
            // ActualHeight trustworthy - no need to defer via Dispatcher.
            UpdateLayout();
            if (!_config.HasCustomSize)
            {
                _defaultHeight = ActualHeight;
            }
            else
            {
                _defaultHeight = Math.Min(_defaultHeight, _config.WindowHeight);
                SizeToContent = SizeToContent.Manual;
                Width = Math.Max(DefaultWidth, _config.WindowWidth);
                Height = Math.Max(_defaultHeight, _config.WindowHeight);
            }

            ReadmeService.WriteReadme();
            LogService.Info($"Rockhound {AppVersion} loaded. {_tracked.Count} ore(s)/categor(y/ies) restored from config.");

            _priceRefreshTimer.Tick += async (_, _) => await RefreshPricesAsync();
            _priceRefreshTimer.Start();

            _ = RefreshPricesAsync();
            _ = PerformUpdateCheckAsync();
        }

        private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            _config.WindowLeft = Left;
            _config.WindowTop = Top;
            _config.TrackedNames = _tracked.ToList();
            ConfigService.Save(_config);
        }

        /// <summary>
        /// Applies the Controller's Text Size slider (AppConfig.TextScale,
        /// 0.80-1.50) to a baseline FontSize. 1.0 = the current (already
        /// 20%-bumped) baseline sizes already baked into every FontSize
        /// literal in this file/MainWindow.xaml.
        /// </summary>
        private double ScaledFont(double baseSize) => baseSize * _config.TextScale;

        // ================================================================
        // Dragging / resizing
        // ================================================================

        private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_config.LockPosition) return;
            if (_resizing) return;
            if (IsDescendantOfInteractiveControl(e.OriginalSource as DependencyObject)) return;

            try { DragMove(); }
            catch (InvalidOperationException) { /* not currently in a left-button-down gesture; safe to ignore */ }
        }

        private static bool IsDescendantOfInteractiveControl(DependencyObject? element)
        {
            while (element != null)
            {
                if (element is TextBox or Button or ScrollBar) return true;
                if (element is FrameworkElement fe && (fe.Name == "ResizeGrip" || fe.Name == "ClearButton")) return true;
                element = System.Windows.Media.VisualTreeHelper.GetParent(element);
            }
            return false;
        }

        // Top/left are never touched by any of these three handlers - only
        // Width and/or Height change, so the window always grows/shrinks
        // anchored at its own top-left corner and never appears to shift
        // position, per Dirk's explicit ask.

        private void RightEdgeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
            => BeginResize(ResizeAxis.Width, (UIElement)sender, e);

        private void BottomEdgeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
            => BeginResize(ResizeAxis.Height, (UIElement)sender, e);

        private void CornerGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
            => BeginResize(ResizeAxis.Both, (UIElement)sender, e);

        private void BeginResize(ResizeAxis mode, UIElement grip, MouseButtonEventArgs e)
        {
            _resizing = true;
            _resizeMode = mode;
            _resizeStartPoint = PointToScreen(Mouse.GetPosition(this));
            _resizeStartWidth = ActualWidth;
            _resizeStartHeight = ActualHeight;
            grip.CaptureMouse();
            e.Handled = true;
        }

        private void EdgeGrip_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_resizing) return;

            var current = PointToScreen(Mouse.GetPosition(this));
            var dx = current.X - _resizeStartPoint.X;
            var dy = current.Y - _resizeStartPoint.Y;

            SizeToContent = SizeToContent.Manual;

            if (_resizeMode is ResizeAxis.Width or ResizeAxis.Both)
                Width = Math.Max(DefaultWidth, Math.Min(ResizeCeilingWidth, _resizeStartWidth + dx));

            if (_resizeMode is ResizeAxis.Height or ResizeAxis.Both)
                Height = Math.Max(_defaultHeight, Math.Min(ResizeCeilingHeight, _resizeStartHeight + dy));
        }

        private void EdgeGrip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_resizing) return;
            _resizing = false;
            _resizeMode = ResizeAxis.None;
            ((UIElement)sender).ReleaseMouseCapture();

            _config.HasCustomSize = true;
            _config.WindowWidth = ActualWidth;
            _config.WindowHeight = ActualHeight;
            ConfigService.Save(_config);
        }

        // ================================================================
        // Search
        // ================================================================

        private void SearchInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            var text = SearchInput.Text;
            SearchPlaceholder.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;
            ClearButton.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

            var query = OreDataService.ParseQuery(text);
            if (query == null)
            {
                SearchResultPanel.Visibility = Visibility.Collapsed;
                SearchNoMatch.Visibility = Visibility.Collapsed;
                return;
            }

            var hits = OreDataService.FindMatches(query, _ores, _categories, _config.OreGradientColor, _categoryColors);
            if (hits.Count == 0)
            {
                SearchResultPanel.Visibility = Visibility.Collapsed;
                SearchNoMatch.Visibility = Visibility.Visible;
                return;
            }

            RenderSearchResults(hits);
            SearchResultPanel.Visibility = Visibility.Visible;
            SearchNoMatch.Visibility = Visibility.Collapsed;
        }

        // One typed number can genuinely match more than one ore/category
        // (28,000 is both ROC Mineables' 7x and Salvage's 14x) - every hit
        // gets its own row here rather than silently picking just one.
        private void RenderSearchResults(List<OreDataService.SearchHit> hits)
        {
            SearchResultList.Items.Clear();

            foreach (var hit in hits)
            {
                var brush = (Brush)new BrushConverter().ConvertFromString(hit.Color)!;

                var row = new Grid { Margin = new Thickness(0, hits.Count > 1 && SearchResultList.Items.Count > 0 ? 4 : 0, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var dot = new Ellipse { Width = 6, Height = 6, Fill = brush, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(dot, 0);

                var name = new TextBlock { Text = hit.Name, FontSize = ScaledFont(15.6), FontWeight = FontWeights.Bold, Foreground = brush, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(name, 1);

                var meta = new TextBlock
                {
                    Text = $"{hit.Value:N0}  ({hit.MultiplierIndex + 1}×)",
                    FontSize = ScaledFont(13.2),
                    Foreground = (Brush)FindResource("TextDimBrush"),
                    Margin = new Thickness(10, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                Grid.SetColumn(meta, 2);

                row.Children.Add(dot);
                row.Children.Add(name);
                row.Children.Add(meta);
                SearchResultList.Items.Add(row);
            }
        }

        private void ClearButton_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            SearchInput.Text = string.Empty;
            SearchInput.Focus();
        }

        /// <summary>
        /// Puts the search box into a disabled "UPDATING" state while a new
        /// version downloads/swaps in - Dirk's explicit ask, so it's obvious
        /// something's happening rather than the app looking frozen for the
        /// several seconds an update takes.
        /// </summary>
        private void SetUpdatingState(bool updating)
        {
            SearchInput.IsEnabled = !updating;
            if (updating)
            {
                SearchInput.Text = string.Empty;
                SearchPlaceholder.Text = "UPDATING";
                SearchPlaceholder.Foreground = (Brush)FindResource("AccentBrush");
                SearchPlaceholder.Visibility = Visibility.Visible;
                SearchResultPanel.Visibility = Visibility.Collapsed;
                SearchNoMatch.Visibility = Visibility.Collapsed;
                ClearButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                SearchPlaceholder.Text = "Input scan ID number";
                SearchPlaceholder.Foreground = (Brush)FindResource("TextMutedBrush");
                SearchPlaceholder.Visibility = Visibility.Visible;
            }
        }

        // ================================================================
        // Tracked list rendering
        // ================================================================

        private void RenderTrackedList()
        {
            TrackedList.Items.Clear();

            var items = new List<(string Name, string Color, List<int> Values)>();
            foreach (var tierName in OreDataService.TierOrder)
                foreach (var ore in _ores.Where(o => o.Tier == tierName))
                    if (_tracked.Contains(ore.Name))
                        items.Add((ore.Name, OreDataService.GetTierColor(tierName, _config.OreGradientColor), ore.Values));
            foreach (var catName in OreDataService.CategoryOrder)
            {
                var cat = _categories.FirstOrDefault(c => c.Name == catName);
                if (cat != null && _tracked.Contains(cat.Name))
                    items.Add((cat.Name, _categoryColors.TryGetValue(cat.Name, out var cc) ? cc : OreDataService.DefaultCategoryColors[cat.Name], cat.Values));
            }

            PlaceholderText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (var item in items)
            {
                var brush = (Brush)new BrushConverter().ConvertFromString(item.Color)!;

                var row = new Grid { Margin = new Thickness(4, 4, 4, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var dot = new Ellipse { Width = 7, Height = 7, Fill = brush, Margin = new Thickness(0, 6, 7, 0), VerticalAlignment = VerticalAlignment.Top };
                Grid.SetColumn(dot, 0);

                var name = new TextBlock
                {
                    Text = item.Name,
                    Foreground = brush,
                    FontWeight = FontWeights.Bold,
                    FontSize = ScaledFont(15.6),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                Grid.SetColumn(name, 1);

                var valuesPanel = new WrapPanel();
                foreach (var v in item.Values)
                {
                    valuesPanel.Children.Add(new TextBlock
                    {
                        Text = v.ToString("N0", CultureInfo.InvariantCulture),
                        Foreground = (Brush)FindResource("TextDimBrush"),
                        FontSize = ScaledFont(14.4),
                        Margin = new Thickness(0, 2, 10, 0)
                    });
                }
                Grid.SetColumn(valuesPanel, 2);

                row.Children.Add(dot);
                row.Children.Add(name);
                row.Children.Add(valuesPanel);
                TrackedList.Items.Add(row);
            }

            TrackedCountText.Text = items.Count.ToString();
            TrackedCountText.Foreground = items.Count > 0
                ? (Brush)FindResource("AccentBrush")
                : (Brush)FindResource("TextMutedBrush");
        }

        /// <summary>
        /// v1.1.0: the old per-tier dot+label legend is gone - ore tier color
        /// is now a single customizable white -&gt; [gradient target] scale
        /// (AppConfig.OreGradientColor, set in the Controller as "Low -&gt;
        /// High"), so the widget face just shows the gradient itself as a
        /// plain strip with no text labels (Dirk: "Plain gradient strip" over
        /// showing every tier name/swatch). Category colors (ROC/FPS/Salvage)
        /// stayed independent, customizable colors as before, so they keep
        /// their own small dot+label key underneath.
        /// </summary>
        private void RenderLegend()
        {
            LegendPanel.Children.Clear();

            var target = (Color)ColorConverter.ConvertFromString(_config.OreGradientColor);
            var gradientBar = new Border
            {
                Width = 200,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 0, 6),
                Background = new LinearGradientBrush(Colors.White, target, new Point(0, 0), new Point(1, 0)),
            };
            LegendPanel.Children.Add(gradientBar);

            var categoryRow = new WrapPanel();
            foreach (var catName in OreDataService.CategoryOrder)
            {
                var colorHex = _categoryColors.TryGetValue(catName, out var cc) ? cc : OreDataService.DefaultCategoryColors[catName];
                var brush = (Brush)new BrushConverter().ConvertFromString(colorHex)!;
                var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 3) };
                item.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = brush, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
                item.Children.Add(new TextBlock { Text = catName, FontSize = ScaledFont(10.8), Foreground = (Brush)FindResource("TextDimBrush") });
                categoryRow.Children.Add(item);
            }
            LegendPanel.Children.Add(categoryRow);
        }

        // ================================================================
        // Gaming Mode / Pin to Front / Lock Position
        // ================================================================

        private void ApplyGamingMode()
        {
            if (_config.GamingMode)
            {
                // AllowsTransparency="True" means Windows composites this as
                // a per-pixel-alpha layered window and only routes mouse
                // input to non-zero-alpha pixels. A truly alpha-0 background
                // (Brushes.Transparent) would be invisible AND un-clickable,
                // so right-click would only fire where a glyph happened to
                // be drawn. Alpha=1 (out of 255) keeps it visually 100%
                // transparent while still giving Windows a hit-testable
                // surface across the whole widget - same fix TD/GRC-100 hit
                // and documented the same way.
                Resources["PanelBackgroundBrush"] = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
                Resources["BorderBrushRes"] = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            }
            else
            {
                Resources["PanelBackgroundBrush"] = new SolidColorBrush(Color.FromArgb(0xF0, 0x10, 0x14, 0x18));
                Resources["BorderBrushRes"] = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            }
        }

        // ================================================================
        // Right-click context menu
        // ================================================================

        private void RootBorder_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            RootBorder.ContextMenu = BuildContextMenu();
            RootBorder.ContextMenu.IsOpen = true;
            e.Handled = true;
        }

        // Shared light text color for the context menu. WPF's ContextMenu opens
        // in its own Popup, which does NOT inherit Foreground from MainWindow's
        // visual tree - anything that doesn't set this explicitly falls back to
        // the OS default MenuItem foreground (black), unreadable on our dark
        // background. Matches MainWindow.xaml's TextPrimaryBrush (#CDD6DD).
        private static readonly SolidColorBrush MenuTextBrush = new(Color.FromRgb(0xCD, 0xD6, 0xDD));

        // WPF's default MenuItem/Separator ControlTemplate reserves a fixed
        // icon/check column on the left with its own theme-driven background
        // (light gray/white in the stock Windows theme) - it ignores whatever
        // Background we set on the MenuItem or ContextMenu, so it showed up
        // as a solid white bar running down the whole left edge of the menu
        // against our dark background. These two replacement templates strip
        // that out entirely: a simple checkmark (drawn in the accent color,
        // only when IsChecked) instead of the built-in icon column, and a
        // plain hairline instead of the default themed separator.
        private static readonly Style MenuItemThemeStyle = BuildMenuItemStyle();
        private static readonly Style MenuSeparatorThemeStyle = BuildMenuSeparatorStyle();

        private static Style BuildMenuItemStyle()
        {
            var bg = new FrameworkElementFactory(typeof(Border), "Bg");
            bg.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });

            var stack = new FrameworkElementFactory(typeof(StackPanel));
            stack.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            stack.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            stack.SetBinding(FrameworkElement.MarginProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });

            var checkHost = new FrameworkElementFactory(typeof(Border));
            checkHost.SetValue(FrameworkElement.WidthProperty, 16.0);
            checkHost.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            var checkMark = new FrameworkElementFactory(typeof(Path), "CheckMark");
            checkMark.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromRgb(0xC9, 0x8A, 0x4B)));
            checkMark.SetValue(Shape.StrokeThicknessProperty, 1.6);
            checkMark.SetValue(Shape.StrokeStartLineCapProperty, PenLineCap.Round);
            checkMark.SetValue(Shape.StrokeEndLineCapProperty, PenLineCap.Round);
            checkMark.SetValue(Shape.StrokeLineJoinProperty, PenLineJoin.Round);
            checkMark.SetValue(Path.DataProperty, Geometry.Parse("M0,3.2 L3.2,6.4 L8.4,0.4"));
            checkMark.SetValue(FrameworkElement.WidthProperty, 9.0);
            checkMark.SetValue(FrameworkElement.HeightProperty, 7.0);
            checkMark.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            checkMark.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            checkMark.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            checkHost.AppendChild(checkMark);

            var header = new FrameworkElementFactory(typeof(ContentPresenter));
            header.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            header.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            stack.AppendChild(checkHost);
            stack.AppendChild(header);
            bg.AppendChild(stack);

            var template = new ControlTemplate(typeof(MenuItem)) { VisualTree = bg };

            var checkedTrigger = new Trigger { Property = MenuItem.IsCheckedProperty, Value = true };
            checkedTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "CheckMark"));
            template.Triggers.Add(checkedTrigger);

            var hoverTrigger = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), "Bg"));
            template.Triggers.Add(hoverTrigger);

            var style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(MenuItem.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(MenuItem.PaddingProperty, new Thickness(10, 5, 16, 5)));
            style.Setters.Add(new Setter(MenuItem.TemplateProperty, template));
            return style;
        }

        private static Style BuildMenuSeparatorStyle()
        {
            var line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(FrameworkElement.HeightProperty, 1.0);
            line.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 4, 8, 4));
            line.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)));

            var template = new ControlTemplate(typeof(Separator)) { VisualTree = line };
            var style = new Style(typeof(Separator));
            style.Setters.Add(new Setter(Separator.TemplateProperty, template));
            return style;
        }

        // The menu is built entirely from real MenuItem/Separator instances
        // (never data-bound items needing generation), so this selector just
        // routes each one to its matching theme Style above - lets both types
        // live in the same ContextMenu.Items without a runtime type mismatch.
        private sealed class MenuItemContainerStyleSelector : StyleSelector
        {
            public static readonly MenuItemContainerStyleSelector Instance = new();

            public override Style SelectStyle(object item, DependencyObject container) => item switch
            {
                Separator => MenuSeparatorThemeStyle,
                MenuItem => MenuItemThemeStyle,
                _ => base.SelectStyle(item, container)
            };
        }

        // Re-templating MenuItem/Separator (above) wasn't enough - the white
        // strip is actually baked into the STOCK ContextMenu chrome itself,
        // not into each item. The default Windows ContextMenu template
        // reserves a fixed-width "icon backdrop" panel down the whole left
        // edge of the popup (drawn once, behind every item, meant to give
        // traditional icon+text menus a light backdrop for their icons) -
        // it paints with its own theme brush and ignores whatever Background
        // we set on the ContextMenu. Only a full custom ContextMenu template
        // (plain Border + ItemsPresenter, no reserved icon column at all)
        // removes it.
        private static readonly Style ContextMenuThemeStyle = BuildContextMenuStyle();

        private static Style BuildContextMenuStyle()
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });

            var itemsHost = new FrameworkElementFactory(typeof(ItemsPresenter));
            itemsHost.SetValue(FrameworkElement.MarginProperty, new Thickness(1));
            border.AppendChild(itemsHost);

            var template = new ControlTemplate(typeof(ContextMenu)) { VisualTree = border };

            var style = new Style(typeof(ContextMenu));
            style.Setters.Add(new Setter(ContextMenu.TemplateProperty, template));
            return style;
        }

        private ContextMenu BuildContextMenu()
        {
            var menu = new ContextMenu
            {
                Background = new SolidColorBrush(Color.FromRgb(0x12, 0x16, 0x1B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Foreground = MenuTextBrush,
                Style = ContextMenuThemeStyle,
                ItemContainerStyleSelector = MenuItemContainerStyleSelector.Instance
            };

            var bulkPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 4, 8, 4) };
            bulkPanel.Children.Add(MakeLinkText("SELECT ALL", () =>
            {
                foreach (var o in _ores) _tracked.Add(o.Name);
                foreach (var c in _categories) _tracked.Add(c.Name);
                RenderTrackedList();
            }));
            bulkPanel.Children.Add(new TextBlock { Text = " · ", Foreground = (Brush)FindResource("TextMutedBrush"), FontSize = 12 });
            bulkPanel.Children.Add(MakeLinkText("CLEAR ALL", () =>
            {
                _tracked.Clear();
                RenderTrackedList();
            }));
            // IsEnabled was previously set to false here, presumably to
            // stop this row from showing the normal MenuItem hover-select
            // highlight (it's two inline text links, not one action). But
            // WPF blocks mouse input to a disabled element AND everything
            // inside it - that silently killed both SELECT ALL and CLEAR
            // ALL's own click handlers, which is why clicking them did
            // nothing. Fix: leave it enabled (so input reaches the child
            // TextBlocks) and use Focusable = false instead to keep it out
            // of keyboard/tab focus, which is the part that actually needed
            // suppressing. StaysOpenOnClick matches every other checkable
            // row in this menu so clicking one doesn't snap the whole menu
            // shut before you're done using it.
            menu.Items.Add(new MenuItem { Header = bulkPanel, Focusable = false, StaysOpenOnClick = true, Background = Brushes.Transparent });
            menu.Items.Add(new Separator());

            for (int i = 0; i < OreDataService.TierOrder.Length; i++)
            {
                var tierName = OreDataService.TierOrder[i];
                var headerText = OreDataService.TierDisplayNames.TryGetValue(tierName, out var display)
                    ? display
                    : tierName;
                // "UEX" used to be appended to every live-priced ore's own
                // price text, where it visually overlapped/collided with the
                // digits. Dirk: "lets pull uex from the price line... just
                // same title line style as legend" - so it's now a single
                // one-time tag on the very first tier header's row instead.
                var trailingTag = i == 0 ? "UEX" : null;
                menu.Items.Add(GroupLabel(headerText.ToUpperInvariant(), trailingTag));
                foreach (var ore in _ores.Where(o => o.Tier == tierName))
                    menu.Items.Add(BuildOreMenuItem(ore));
            }

            menu.Items.Add(new Separator());
            menu.Items.Add(GroupLabel("CATEGORIES"));
            foreach (var catName in OreDataService.CategoryOrder)
            {
                var cat = _categories.First(c => c.Name == catName);
                menu.Items.Add(BuildCategoryMenuItem(cat));
            }

            menu.Items.Add(new Separator());
            menu.Items.Add(BuildCheckItem("Gaming Mode", _config.GamingMode, () =>
            {
                _config.GamingMode = !_config.GamingMode;
                ApplyGamingMode();
                ConfigService.Save(_config);
            }));
            menu.Items.Add(BuildCheckItem("Pin to Front", _config.AlwaysOnTop, () =>
            {
                _config.AlwaysOnTop = !_config.AlwaysOnTop;
                Topmost = _config.AlwaysOnTop;
                ConfigService.Save(_config);
            }));
            menu.Items.Add(BuildCheckItem("Start with Windows", StartupService.IsEnabled(), () =>
            {
                StartupService.SetEnabled(!StartupService.IsEnabled());
            }));
            menu.Items.Add(BuildCheckItem("Lock Position", _config.LockPosition, () =>
            {
                _config.LockPosition = !_config.LockPosition;
                ConfigService.Save(_config);
            }));

            menu.Items.Add(new Separator());
            menu.Items.Add(BuildActionItem("README", () => ReadmeService.OpenReadme()));

            menu.Items.Add(new Separator());
            menu.Items.Add(BuildActionItem("Exit", () => Application.Current.Shutdown()));

            return menu;
        }

        private TextBlock MakeLinkText(string text, Action onClick)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = ScaledFont(10.8),
                Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x7A, 0x84)),
                Cursor = Cursors.Hand
            };
            tb.MouseLeftButtonUp += (_, _) => onClick();
            return tb;
        }

        /// <summary>
        /// trailingTag, when set, renders a small secondary tag on the SAME
        /// row as the header text - used exactly once, on the very first
        /// tier header ("LEGEND"), to carry the one-time "UEX" marker that
        /// used to be appended to every individual live-priced ore's price
        /// text instead (see BuildContextMenu's tier loop / BuildOreMenuItem).
        /// </summary>
        private MenuItem GroupLabel(string text, string? trailingTag = null)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            panel.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = ScaledFont(10.8),
                // Muted, but still legible against #12161B - the previous
                // 0x565F65 was close enough to the menu background to read
                // as black at a glance.
                Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x94, 0x9B)),
            });
            if (trailingTag != null)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = "  " + trailingTag,
                    FontSize = ScaledFont(9),
                    Foreground = new SolidColorBrush(Color.FromRgb(0x5C, 0x65, 0x69)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 1, 0, 0)
                });
            }

            return new MenuItem
            {
                Header = panel,
                IsEnabled = false,
                IsHitTestVisible = false
            };
        }

        private MenuItem BuildOreMenuItem(OreEntry ore)
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(OreDataService.GetTierColor(ore.Tier, _config.OreGradientColor))!;
            var isLive = OreDataService.LiveUpdatableOreNames.Contains(ore.Name);
            // v1.1.0: "UEX" no longer appears per-row (it collided visually
            // with the price digits - see the tier-header trailingTag above
            // instead). Live-priced ores (18/26) now show a plain number;
            // snapshot-only ores (the other 8 - see
            // OreDataService.LiveUpdatableOreNames / DATA PROVENANCE in the
            // handoff) keep their "*" as their only marker.
            var priceText = ore.PriceAuecPerScu.ToString("N0", CultureInfo.InvariantCulture) + (isLive ? "" : "*");

            var panel = new StackPanel { Orientation = Orientation.Horizontal, Width = 220 };
            panel.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = brush, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(new TextBlock { Text = ore.Name, Foreground = brush, VerticalAlignment = VerticalAlignment.Center, Width = 96 });
            panel.Children.Add(new TextBlock
            {
                Text = priceText,
                Foreground = (Brush)new BrushConverter().ConvertFromString(_config.PriceColor)!,
                FontSize = ScaledFont(12),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Width = 100,
                TextAlignment = TextAlignment.Right
            });

            var item = new MenuItem
            {
                Header = panel,
                IsCheckable = true,
                IsChecked = _tracked.Contains(ore.Name),
                StaysOpenOnClick = true
            };
            item.Click += (_, _) =>
            {
                if (_tracked.Contains(ore.Name)) _tracked.Remove(ore.Name); else _tracked.Add(ore.Name);
                RenderTrackedList();
            };
            return item;
        }

        private MenuItem BuildCategoryMenuItem(OreCategory cat)
        {
            var colorHex = _categoryColors.TryGetValue(cat.Name, out var cc) ? cc : OreDataService.DefaultCategoryColors[cat.Name];
            var brush = (Brush)new BrushConverter().ConvertFromString(colorHex)!;
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = brush, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(new TextBlock { Text = cat.Name, Foreground = brush, VerticalAlignment = VerticalAlignment.Center });

            var item = new MenuItem
            {
                Header = panel,
                IsCheckable = true,
                IsChecked = _tracked.Contains(cat.Name),
                StaysOpenOnClick = true
            };
            item.Click += (_, _) =>
            {
                if (_tracked.Contains(cat.Name)) _tracked.Remove(cat.Name); else _tracked.Add(cat.Name);
                RenderTrackedList();
            };
            return item;
        }

        private static MenuItem BuildCheckItem(string label, bool isChecked, Action onToggle)
        {
            var item = new MenuItem { Header = label, Foreground = MenuTextBrush, IsCheckable = true, IsChecked = isChecked, StaysOpenOnClick = true };
            item.Click += (_, _) => onToggle();
            return item;
        }

        private static MenuItem BuildActionItem(string label, Action onClick)
        {
            var item = new MenuItem { Header = label, Foreground = MenuTextBrush };
            item.Click += (_, _) => onClick();
            return item;
        }

        // ================================================================
        // Price refresh (UEX, every 60 min + on startup)
        // ================================================================

        private async System.Threading.Tasks.Task RefreshPricesAsync()
        {
            var updated = await PriceRefreshService.RefreshAsync(_ores);
            if (updated >= 0)
                LogService.Info($"Price refresh complete: {updated} ore(s) updated from UEX.");
        }

        // ================================================================
        // Auto-update
        // ================================================================

        // "Check for Updates" used to also be a right-click menu action -
        // Dirk: "it will just do that on startup, no need for it, the menu
        // is already plenty packed" - so this only ever runs once, from
        // Window_Loaded, now.
        private async System.Threading.Tasks.Task PerformUpdateCheckAsync()
        {
            var info = await UpdateService.CheckForUpdateAsync(AppVersion);
            if (info == null) return;

            LogService.Info($"Update {info.Version} found - downloading.");
            SetUpdatingState(true);

            var ok = await UpdateService.DownloadAndPrepareUpdateAsync(info.DownloadUrl);
            if (ok)
            {
                LogService.Info("Update prepared - shutting down for swap.");
                Application.Current.Shutdown();
            }
            else
            {
                LogService.Warn("Update download/prepare failed - staying on current version.");
                SetUpdatingState(false);
            }
        }
    }
}
