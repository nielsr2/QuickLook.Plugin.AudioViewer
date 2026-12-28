using System;

namespace QuickLook.Plugin.AudioViewer.Settings
{
    /// <summary>
    /// Size limits for the user-resizable settings panel. Pure arithmetic, kept free of WPF so
    /// the clamping is unit-tested. Widths and heights grow with the Windows text size
    /// (<c>textScale</c>, 1 = 100 %), so the labels that fit at the minimum still do.
    /// </summary>
    internal static class SettingsPaneMetrics
    {
        internal const double MinWidth = 420;
        internal const double MaxWidth = 760;
        internal const double MinHeight = 240;

        internal const double DefaultWidth = 480;
        internal const double DefaultHeight = 380;

        /// <summary>
        /// Vertical room reserved for the transport bar above the panel, its drop shadow
        /// and the taskbar, so it never runs to the very edge of the work area.
        /// </summary>
        internal const double WorkAreaMargin = 140;

        internal static double ClampWidth(double width, double textScale = 1) =>
            double.IsNaN(width) ? DefaultWidth * textScale
                : Clamp(width, MinWidth * textScale, MaxWidth * textScale);

        internal static double ClampHeight(double height, double workAreaHeight, double textScale = 1)
        {
            // Never below MinHeight, so a degenerate work area still yields a usable panel.
            double max = double.IsNaN(workAreaHeight)
                ? DefaultHeight * textScale
                : Math.Max(MinHeight, workAreaHeight - WorkAreaMargin);
            if (double.IsNaN(height)) height = DefaultHeight * textScale;
            return Clamp(height, Math.Min(MinHeight * textScale, max), max);
        }

        // .NET Framework 4.8 has no Math.Clamp.
        private static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
