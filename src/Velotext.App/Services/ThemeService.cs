// Velotext: applies the Fluent theme (dark, light or system) with Velotext's space palette, also in Windows high contrast.
// Copyright (c) 2026 Velotext contributors. Licensed under the MIT License.

using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Velotext.App.Views;
using Velotext.Core.Settings;

namespace Velotext.App.Services;

/// <summary>
/// Applies the theme. The Windows Fluent theme supplies the controls; Velotext's space palette supplies every
/// colour, so contrast does not depend on the user's accent colour. When Windows high contrast is on, the
/// system colours are used in every theme.
/// </summary>
public sealed class ThemeService : IDisposable
{
    private readonly Application _application;
    private ResourceDictionary? _palette;
    private readonly Func<bool> _highContrast;
    private ResourceDictionary? _styles;
    private AppTheme _theme;

    /// <summary>Creates the service for the running application.</summary>
    /// <param name="application">The WPF application.</param>
    public ThemeService(Application application)
        : this(application, () => SystemParameters.HighContrast)
    {
    }

    /// <summary>Creates the service with its own high contrast check, for tests.</summary>
    /// <param name="application">The WPF application.</param>
    /// <param name="highContrast">Returns true when high contrast is on.</param>
    internal ThemeService(Application application, Func<bool> highContrast)
    {
        _highContrast = highContrast;
        _application = application ?? throw new ArgumentNullException(nameof(application));
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
    }

    /// <summary>True when the dark palette is active.</summary>
    public bool IsDark { get; private set; }

    /// <summary>Applies a theme.</summary>
    /// <param name="theme">The theme from settings.</param>
    public void Apply(AppTheme theme)
    {
        _theme = theme;
        IsDark = theme switch
        {
            AppTheme.Light => false,
            AppTheme.System => !SystemUsesLightTheme(),
            _ => true,
        };

#pragma warning disable WPF0001 // Fluent ThemeMode is marked experimental in .NET 10 but is the supported way to get Fluent controls.
        _application.ThemeMode = IsDark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001

        var dictionaries = _application.Resources.MergedDictionaries;
        if (_palette is not null)
        {
            dictionaries.Remove(_palette);
        }

        // Always a fresh dictionary: the high contrast one reads the system colours while it loads.
        var palette = _highContrast() ? "HighContrast" : IsDark ? "Dark" : "Light";
        _palette = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Velotext;component/Themes/Space.{palette}.xaml", UriKind.Absolute),
        };
        dictionaries.Add(_palette);

        // Shared styles build on the Fluent styles, so they load once the Fluent theme is in place.
        if (_styles is null)
        {
            _styles = new ResourceDictionary { Source = new Uri("pack://application:,,,/Velotext;component/Themes/Styles.xaml", UriKind.Absolute) };
            dictionaries.Add(_styles);
        }

        foreach (Window window in _application.Windows)
        {
            WindowCaption.Apply(window);
        }
    }

    /// <summary>Stops listening for Windows theme changes.</summary>
    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
    }

    /// <summary>Contrast ratio between two colours (WCAG relative luminance).</summary>
    /// <param name="a">First colour.</param>
    /// <param name="b">Second colour.</param>
    public static double Contrast(Color a, Color b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    private static bool SystemUsesLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        // The colours of a high contrast theme can change while it stays on, whatever theme the user chose here.
        if ((_theme == AppTheme.System || _highContrast())
            && e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Accessibility)
        {
            _application.Dispatcher.BeginInvoke(() => Apply(_theme));
        }
    }

    private void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
        {
            _application.Dispatcher.BeginInvoke(() => Apply(_theme));
        }
    }
}
