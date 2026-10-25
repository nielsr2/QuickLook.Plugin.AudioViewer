using System;
using QuickLook.Plugin.AudioViewer.Settings;

namespace QuickLook.Plugin.AudioViewer.Audio
{
    /// <summary>
    /// Pure math behind the time zoom. The timeline is pxPerSec × duration wide, from
    /// "fit" (the whole file in the viewport) up to the density the waveform was computed
    /// at (Overview mode), or up to a deep-zoom limit (Deep mode, where the visible range
    /// is re-rendered; see <see cref="DetailTiles"/>).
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

        /// <summary>
        /// Widest timeline deep zoom will lay out, in DIP. The timeline is one real WPF
        /// element; past a few million DIP the renderer's single-precision coordinates
        /// start to wobble, so long files stop short of the configured limit.
        /// </summary>
        public const double MaxDeepTimelineWidth = 4_000_000;

        /// <summary>Pixels per sample at the <see cref="DeepZoomLimit.Samples"/> limit.</summary>
        public const double PxPerSampleAtLimit = 8;

        public static double LimitPxPerSec(DeepZoomLimit limit, int sampleRate)
        {
            switch (limit)
            {
                case DeepZoomLimit.Millisecond: return 1000;
                case DeepZoomLimit.TenthMillisecond: return 10000;
                default: return PxPerSampleAtLimit * Math.Max(1, sampleRate);
            }
        }

        /// <summary>The deep-zoom ceiling: the configured limit, capped by the timeline width, never below fit.</summary>
        public static double DeepMaxPxPerSec(double limitPxPerSec, double durationSeconds, double fitPxPerSec)
        {
            double widthCap = durationSeconds > 0 ? MaxDeepTimelineWidth / durationSeconds : limitPxPerSec;
            return Math.Max(fitPxPerSec, Math.Min(limitPxPerSec, widthCap));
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
