// Velotext: tests for the space palettes (contrast, no foreign colours, high contrast) and the new window layout.
// Copyright (c) 2026 Velotext contributors. Licensed under the MIT License.

using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Velotext.App.Services;
using Velotext.App.ViewModels;
using Velotext.App.Views;
using Velotext.Core.Settings;

namespace Velotext.App.Tests;

/// <summary>
/// The palettes are readable in both themes, no control shows the Windows accent colour, high contrast uses the
/// system colours, and the window keeps every part reachable at its smallest size.
/// </summary>
public sealed class ThemeTests : IDisposable
{
    private static readonly string[] s_themes = ["Dark", "Light"];

    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    /// <summary>Text on the surfaces it can lie on: at least 4.5:1.</summary>
    public static TheoryData<string, string> TextPairs { get; } = Pairs(
        ("Text", "Bg Surface Raised Hover RaisedHover Pressed"),
        ("TextMuted", "Bg Surface Raised Hover RaisedHover"),
        ("OnAction", "Action ActionHover ActionPressed"),
        ("OnSelected", "Selected"),
        ("OnSelectedMuted", "Selected"),
        ("OnSelectedWarn", "Selected"),
        ("BandText", "BandSky BandPlanetFar BandPlanetNear"),
        ("BandMuted", "BandSky BandPlanetFar BandPlanetNear"),
        ("Warn", "Bg Surface Raised Hover"),
        ("Err", "Bg Surface Raised"));

    /// <summary>Icons, borders and focus rings on the surfaces they can touch: at least 3:1.</summary>
    public static TheoryData<string, string> MarkPairs { get; } = Pairs(
        ("Mark", "Bg Surface Raised Hover"),
        ("StrokeStrong", "Bg Surface Raised"),
        ("Focus", "Bg Surface Raised"),
        ("FocusOnSelected", "Selected"),
        ("OnSelectedErr", "Selected"),
        ("Ok", "Bg"),
        ("OnMark", "Mark"));

    private static TheoryData<string, string> Pairs(params (string Front, string Backs)[] pairs)
    {
        var data = new TheoryData<string, string>();
        foreach (var (front, backs) in pairs)
        {
            foreach (var back in backs.Split(' '))
            {
                data.Add(front, back);
            }
        }

        return data;
    }

    private static ResourceDictionary Palette(string name) =>
        new() { Source = new Uri($"pack://application:,,,/Velotext;component/Themes/Space.{name}.xaml", UriKind.Absolute) };

    private static void AssertContrast(string front, string back, double minimum) => WpfThread.Run(() =>
    {
        foreach (var theme in s_themes)
        {
            var palette = Palette(theme);
            var ratio = ThemeService.Contrast((Color)palette[$"Velotext.{front}Color"], (Color)palette[$"Velotext.{back}Color"]);
            Assert.True(ratio >= minimum, $"{theme}: {front} on {back} is {ratio:0.00}, needs {minimum}");
        }
    });

    [Theory]
    [MemberData(nameof(TextPairs))]
    public void Text_is_readable_in_both_themes(string front, string back) => AssertContrast(front, back, 4.5);

    [Theory]
    [MemberData(nameof(MarkPairs))]
    public void Marks_borders_and_focus_are_visible_in_both_themes(string front, string back) => AssertContrast(front, back, 3);

    [Fact]
    public void Every_palette_defines_the_same_roles() => WpfThread.Run(() =>
    {
        static string[] Brushes(ResourceDictionary palette) =>
            [.. palette.Keys.OfType<string>().Where(k => k.StartsWith("Velotext.", StringComparison.Ordinal) && palette[k] is Brush).Order(StringComparer.Ordinal)];

        var dark = Brushes(Palette("Dark"));
        Assert.True(dark.Length > 30);
        Assert.Equal(dark, Brushes(Palette("Light")));
        Assert.Equal(dark, Brushes(Palette("HighContrast")));
    });

    [Fact]
    public void Title_bar_colour_uses_the_win32_order() => Assert.Equal(0x211C16u, WindowCaption.ToColorRef(Color.FromRgb(0x16, 0x1C, 0x21)));

    [Fact]
    public void High_contrast_uses_system_colours_in_every_theme() => WithWindow(AppTheme.Dark, highContrast: true, (window, vm) =>
    {
        Assert.Equal(SystemColors.WindowColor, Assert.IsType<SolidColorBrush>(window.Background).Color);
        Assert.Equal(SystemColors.WindowTextColor, Assert.IsType<SolidColorBrush>(window.Foreground).Color);
        vm.SelectedNode = FirstPhrase(vm);
        Settle(window);
        vm.SelectedNode = vm.MostUsed;
        Settle(window);
    });

    [Theory]
    [InlineData(AppTheme.Dark)]
    [InlineData(AppTheme.Light)]
    public void No_control_shows_a_colour_from_outside_the_palette(AppTheme theme) => WithWindow(theme, highContrast: false, (window, vm) =>
    {
        var palette = Palette(theme.ToString());
        var allowed = palette.Values.OfType<Color>().ToHashSet();
        var foreign = new HashSet<string>();
        var phrase = FirstPhrase(vm);
        phrase.AddHotkeyTriggerCommand.Execute(null);
        _env.Usage.RecordUse(phrase.Id, 10);
        foreach (var node in new TreeNodeViewModel?[] { null, phrase, phrase.Parent, vm.MostUsed })
        {
            vm.SelectedNode = node;
            Settle(window);
            CollectForeign(window, allowed, foreign);
        }

        Assert.Empty(foreign);
    });

    [Fact]
    public void Small_window_keeps_all_triggers_reachable() => WithWindow(AppTheme.Dark, highContrast: false, (window, vm) =>
    {
        (window.Width, window.Height) = (760, 480);
        var phrase = FirstPhrase(vm);
        vm.SelectedNode = phrase;
        for (var i = 0; i < 6; i++)
        {
            phrase.AddTypedTriggerCommand.Execute(null);
        }

        Settle(window);
        Settle(window);
        Assert.True(window.EditorScroller.ScrollableHeight > 0);
        window.EditorScroller.ScrollToEnd();
        Settle(window);
        var lowest = window.EditorGrid.TranslatePoint(new Point(0, window.EditorGrid.ActualHeight), window.EditorScroller).Y;
        Assert.InRange(lowest, 0, window.EditorScroller.ActualHeight + 1);
        Assert.InRange(window.ContentEditor.ActualHeight, 150, 480);

        // Back to one trigger and a large window: the editor fills the panel again without scrolling.
        while (phrase.Triggers.Count > 1)
        {
            phrase.Triggers.RemoveAt(1);
        }

        (window.Width, window.Height) = (1120, 740);
        Settle(window);
        Settle(window);
        Assert.Equal(0, window.EditorScroller.ScrollableHeight, 1);
    });

    [Fact]
    public void Folder_view_follows_the_folder_and_its_parents() => WithWindow(AppTheme.Dark, highContrast: false, (_, vm) =>
    {
        var folder = vm.TreeRoots.OfType<FolderViewModel>().First();
        vm.SelectedNode = folder;
        Assert.Same(folder, vm.SelectedFolder);
        Assert.False(vm.IsEmptyEditorVisible);
        Assert.Equal("Export folder", vm.ExportLabel);
        Assert.Equal("1 phrase", folder.PhraseCountText);

        vm.NewFolderCommand.Execute(null);
        var inner = Assert.IsType<FolderViewModel>(vm.SelectedNode);
        inner.EndRename(cancel: false);
        Assert.Same(folder, inner.Parent);
        var notified = new List<string?>();
        folder.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        vm.NewPhraseCommand.Execute(null);

        Assert.Equal("2 phrases", folder.PhraseCountText);
        Assert.Contains(nameof(FolderViewModel.PhraseCountText), notified);
        Assert.Equal("Export phrase", vm.ExportLabel);

        vm.SelectedNode = vm.Recent;
        Assert.Null(vm.SelectedFolder);
        Assert.True(vm.IsEmptyEditorVisible);
        Assert.Equal("Export all phrases", vm.ExportLabel);
    });

    [Fact]
    public void List_rows_expand_and_select_through_ui_automation() => WithWindow(AppTheme.Dark, highContrast: false, (window, vm) =>
    {
        var folder = vm.TreeRoots.OfType<FolderViewModel>().First();
        var tree = UIElementAutomationPeer.CreatePeerForElement(window.Tree);
        var row = tree.GetChildren().Single(p => p.GetName() == folder.AccessibleName);
        Assert.Equal(AutomationControlType.TreeItem, row.GetAutomationControlType());

        var expand = Assert.IsType<IExpandCollapseProvider>(row.GetPattern(PatternInterface.ExpandCollapse), exactMatch: false);
        expand.Collapse();
        Assert.False(folder.IsExpanded);
        expand.Expand();
        Assert.True(folder.IsExpanded);
        Assert.IsType<ISelectionItemProvider>(row.GetPattern(PatternInterface.SelectionItem), exactMatch: false).Select();
        Assert.Same(folder, vm.SelectedNode);
    });

    [Fact]
    public void Rename_in_the_folder_view_works_when_a_search_hides_the_folder() => WithWindow(AppTheme.Dark, highContrast: false, (window, vm) =>
    {
        var folder = vm.TreeRoots.OfType<FolderViewModel>().First();
        vm.SelectedNode = folder;
        vm.SearchText = "nothing matches this";
        Settle(window);
        var rename = Descendants(window).OfType<Button>().Single(b => b.Content as string == "Rename");

        rename.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        Assert.Equal(string.Empty, vm.SearchText);
        Assert.True(folder.IsRenaming);
        Assert.Same(folder, vm.SelectedNode);
    });

    private void WithWindow(AppTheme theme, bool highContrast, Action<MainWindow, MainViewModel> test) => WpfThread.Run(() =>
    {
        using var service = new ThemeService(Application.Current, () => highContrast);
        service.Apply(theme);
        using var vm = _env.CreateMainViewModel();
        var window = new MainWindow(vm) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, Width = 1120, Height = 740 };
        window.Show();
        Settle(window);
        try
        {
            test(window, vm);
        }
        finally
        {
            window.Close();
        }
    });

    private static PhraseViewModel FirstPhrase(MainViewModel vm) => vm.TreeRoots.OfType<FolderViewModel>().First().Children.OfType<PhraseViewModel>().First();

    private static void Settle(Window window)
    {
        window.UpdateLayout();
        WindowSnapshot.Pump();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var inner in Descendants(child))
            {
                yield return inner;
            }
        }
    }

    private static void CollectForeign(Window window, HashSet<Color> allowed, HashSet<string> foreign)
    {
        foreach (var element in Descendants(window).OfType<UIElement>().Where(e => e.IsVisible))
        {
            var brushes = element switch
            {
                Border b => [b.Background, b.BorderThickness == default ? null : b.BorderBrush],
                Shape s => [s.Fill, s.Stroke],
                TextBlock t => [t.Foreground],
                Panel p => [p.Background],
                _ => Array.Empty<Brush?>(),
            };
            foreach (var brush in brushes)
            {
                var colors = brush switch
                {
                    SolidColorBrush solid when brush.Opacity > 0 => [solid.Color],
                    GradientBrush gradient => gradient.GradientStops.Select(s => s.Color),
                    _ => Enumerable.Empty<Color>(),
                };
                foreach (var color in colors.Where(c => c.A > 0 && !allowed.Contains(c)))
                {
                    foreign.Add($"{color} on {element.GetType().Name} '{(element as FrameworkElement)?.Name}' in {(element as FrameworkElement)?.TemplatedParent?.GetType().Name}");
                }
            }
        }
    }
}
