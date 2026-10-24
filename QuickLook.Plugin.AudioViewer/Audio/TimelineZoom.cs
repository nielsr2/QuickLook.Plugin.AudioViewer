using System;

namespace QuickLook.Plugin.AudioViewer.Audio
{
    /// <summary>
    /// Pure math behind the time zoom. Zoom is a layout change only: the timeline is
    /// pxPerSec × duration wide, between "fit" (the whole file in the viewport) and the
    /// density the waveform was actually computed at. Nothing is re-read or re-rendered.
    /// </summary>
    internal static class TimelineZoom
    {
        /// <summary>Zoom factor per wheel notch (one notch = a delta of 120).</summary>
        public const double StepBase = 1.25;

        public static double FitPxPerSec(double viewportWidth, double durationSeconds)
            => viewportWidth > 0 && durationSeconds > 0 ? viewportWidth / durationSeconds : 0;

        /// <summary>
        /// The deepest zoom: the computed data density, but never below fit — a short file
        /// that already stretches to fill the pane simply cannot zoom in.
        /// </summary>
        public static double MaxPxPerSec(int dataColumns, double durationSeconds, double fitPxPerSec)
        {
            double native = durationSeconds > 0 ? dataColumns / durationSeconds : 0;
            return Math.Max(fitPxPerSec, native);
        }

        public static double Clamp(double pxPerSec, double fit, double max)
            => pxPerSec < fit ? fit : pxPerSec > max ? max : pxPerSec;

        /// <summary>
        /// Scale by <see cref="StepBase"/> per notch, proportionally for the fractional
        /// deltas precision touchpads send.
        /// </summary>
        public static double Step(double pxPerSec, int wheelDelta)
            => pxPerSec * Math.Pow(StepBase, wheelDelta / 120.0);

        /// <summary>
        /// The scroll offset that keeps the time under viewport x <paramref name="anchorX"/>
        /// in place across a zoom, clamped to the scrollable range of the new width.
        /// </summary>
        public static double AnchoredOffset(double oldPxPerSec, double newPxPerSec, double anchorX,
            double oldOffset, double newWidth, double viewportWidth)
        {
            double maxOffset = Math.Max(0, newWidth - viewportWidth);
            if (oldPxPerSec <= 0) return 0;
            double off = (oldOffset + anchorX) * newPxPerSec / oldPxPerSec - anchorX;
            return off < 0 ? 0 : off > maxOffset ? maxOffset : off;
        }
    }
}
