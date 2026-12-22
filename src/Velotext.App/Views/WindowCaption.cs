// Velotext: gives the standard Windows title bar the colour of the window below it.
// Copyright (c) 2026 Velotext contributors. Licensed under the MIT License.

using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Velotext.App.Interop;

namespace Velotext.App.Views;

/// <summary>
/// Colours the title bar on Windows 11 (build 22000 and later). The title bar stays the standard one, with its
/// snap layouts and buttons. In high contrast, and when Windows refuses, the system colour stays.
/// </summary>
internal static class WindowCaption
{
    private const int FirstBuildWithCaptionColors = 22000;

    /// <summary>Applies the current theme to the title bar. Does nothing before the window has a handle.</summary>
    /// <param name="window">The window.</param>
    public static void Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || Environment.OSVersion.Version.Build < FirstBuildWithCaptionColors)
        {
            return;
        }

        Set(handle, NativeMethods.DwmCaptionColor, "Velotext.BgColor");
        Set(handle, NativeMethods.DwmCaptionTextColor, "Velotext.TextColor");

        void Set(IntPtr target, int attribute, string key)
        {
            // The high contrast palette has no colour entries, which selects the Windows default.
            var value = window.TryFindResource(key) is Color color ? ToColorRef(color) : NativeMethods.DwmDefaultColor;
            _ = NativeMethods.DwmSetWindowAttribute(target, attribute, in value, sizeof(uint));
        }
    }

    /// <summary>Converts a colour to the Win32 order (blue, green, red).</summary>
    /// <param name="color">The colour.</param>
    internal static uint ToColorRef(Color color) => (uint)(color.R | (color.G << 8) | (color.B << 16));
}
