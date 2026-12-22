// Velotext: the one drawing in the app: the cropped edge of a planet with one orbit and one small moon.
// Copyright (c) 2026 Velotext contributors. Licensed under the MIT License.

using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace Velotext.App.Views;

/// <summary>
/// Draws a planet horizon across its full width. It is decoration only: a few vector shapes without animation or
/// images, hidden from screen readers and from the mouse. The colours come from the theme.
/// </summary>
public sealed class PlanetHorizon : FrameworkElement
{
    /// <summary>Identifies <see cref="Far"/>.</summary>
    public static readonly DependencyProperty FarProperty = Register(nameof(Far));

    /// <summary>Identifies <see cref="Near"/>.</summary>
    public static readonly DependencyProperty NearProperty = Register(nameof(Near));

    /// <summary>Identifies <see cref="Orbit"/>.</summary>
    public static readonly DependencyProperty OrbitProperty = Register(nameof(Orbit));

    /// <summary>Identifies <see cref="Moon"/>.</summary>
    public static readonly DependencyProperty MoonProperty = Register(nameof(Moon));

    /// <summary>Creates the drawing.</summary>
    public PlanetHorizon()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
    }

    /// <summary>The lit side of the planet.</summary>
    public Brush? Far
    {
        get => (Brush?)GetValue(FarProperty);
        set => SetValue(FarProperty, value);
    }

    /// <summary>The night side of the planet.</summary>
    public Brush? Near
    {
        get => (Brush?)GetValue(NearProperty);
        set => SetValue(NearProperty, value);
    }

    /// <summary>The orbit line.</summary>
    public Brush? Orbit
    {
        get => (Brush?)GetValue(OrbitProperty);
        set => SetValue(OrbitProperty, value);
    }

    /// <summary>The moon on the orbit.</summary>
    public Brush? Moon
    {
        get => (Brush?)GetValue(MoonProperty);
        set => SetValue(MoonProperty, value);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => null!;

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var (width, height) = (ActualWidth, ActualHeight);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        // The planet is wider than the view: only its top edge shows, highest at two thirds of the width.
        var radius = Math.Max(width * 0.95, height * 2);
        var planet = new Point(width * 0.66, (height * 0.38) + radius);
        drawingContext.DrawEllipse(Far, null, planet, radius, radius);

        // The night side is the same disc moved away from the light.
        drawingContext.DrawEllipse(Near, null, new Point(planet.X + (width * 0.10), planet.Y + (height * 0.22)), radius, radius);

        var orbit = radius + (height * 0.20);
        drawingContext.DrawEllipse(null, new Pen(Orbit, 1), planet, orbit, orbit);
        const double MoonAngle = -0.24;
        drawingContext.DrawEllipse(Moon, null, new Point(planet.X + (orbit * Math.Sin(MoonAngle)), planet.Y - (orbit * Math.Cos(MoonAngle))), 4, 4);
    }

    private static DependencyProperty Register(string name) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(PlanetHorizon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
}
