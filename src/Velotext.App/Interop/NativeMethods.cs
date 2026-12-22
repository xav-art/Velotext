// Velotext: the few Win32 functions the application layer needs directly.
// Copyright (c) 2026 Velotext contributors. Licensed under the MIT License.

using System.Runtime.InteropServices;

namespace Velotext.App.Interop;

/// <summary>Win32 functions used by the application layer.</summary>
internal static partial class NativeMethods
{
    /// <summary>System metric: width of a small icon in pixels (tray icon size at the current DPI).</summary>
    public const int SmCxSmIcon = 49;

    /// <summary>Window attribute: title bar colour.</summary>
    public const int DwmCaptionColor = 35;

    /// <summary>Window attribute: title bar text colour.</summary>
    public const int DwmCaptionTextColor = 36;

    /// <summary>Colour value that gives a window attribute back to Windows.</summary>
    public const uint DwmDefaultColor = 0xFFFFFFFF;

    /// <summary>Sets a window attribute of the desktop window manager. Returns 0 when it worked.</summary>
    /// <param name="window">Window handle.</param>
    /// <param name="attribute">The attribute.</param>
    /// <param name="value">The value.</param>
    /// <param name="size">Size of the value in bytes.</param>
    [LibraryImport("dwmapi.dll")]
    public static partial int DwmSetWindowAttribute(IntPtr window, int attribute, in uint value, int size);

    /// <summary>Reads a system metric.</summary>
    /// <param name="index">Metric index.</param>
    [LibraryImport("user32.dll")]
    public static partial int GetSystemMetrics(int index);
}
