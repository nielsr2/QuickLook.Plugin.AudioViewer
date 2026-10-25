using System;
using QuickLook.Plugin.AudioViewer.Settings;

namespace QuickLook.Plugin.AudioViewer.Audio
{
    /// <summary>What to read for a deep-zoom waveform tile, and the time span it covers.</summary>
    internal struct WaveformTilePlan
    {
        public long StartFrame;
        public int FramesPerColumn;
        public int Columns;
        public double StartSeconds;
        public double EndSeconds;
        public bool IsEmpty => Columns < 1;
    }

    /// <summary>What to read for a deep-zoom spectrogram tile, and the time span it covers.</summary>
    internal struct SpectrogramTilePlan
    {
        /// <summary>First sample frame fed to the STFT.</summary>
        public long ReadStartFrame;
        /// <summary>Centre sample of STFT frame 0; frame f is centred on this + f × Hop.</summary>
        public long FirstCentreFrame;
        public int Hop;
        public int Frames;
        /// <summary>Column f (one per STFT frame) spans [centre − hop/2, centre + hop/2].</summary>
        public double StartSeconds;
        public double EndSeconds;
        public bool IsEmpty => Frames < 1;
    }

    /// <summary>
    /// Pure planning for deep-zoom detail tiles: once the zoom passes the density the
    /// overview was computed at, the visible range is re-read and rendered at screen
    /// resolution, and drawn over the stretched overview at its true time span.
    /// </summary>
    internal static class DetailTiles
    {
        /// <summary>True when the view shows more px/s than the overview has data for.</summary>
        public static bool NeedsDetail(double pxPerSec, double overviewPxPerSec)
            => overviewPxPerSec > 0 && pxPerSec > overviewPxPerSec * 1.001;

        public static int HopFloor(int fftSize, DeepZoomOverlap overlap)
        {
            int div = overlap == DeepZoomOverlap.Percent75 ? 4 : overlap == DeepZoomOverlap.Percent87 ? 8 : 16;
            return Math.Max(1, fftSize / div);
        }

        /// <summary>
        /// Columns of equal width (a whole number of frames each) covering [t0, t1]. A
        /// remainder column, as <see cref="WaveformData.Compute(NAudio.Wave.WaveStream,int,System.Threading.CancellationToken)"/>
        /// would make of an uneven split, would draw a wider span into one pixel, so the
        /// tile overshoots the range slightly instead.
        /// </summary>
        public static WaveformTilePlan PlanWaveform(double t0, double t1, int sampleRate,
            long totalFrames, int targetColumns)
        {
            var plan = new WaveformTilePlan();
            if (sampleRate <= 0 || totalFrames <= 0 || targetColumns < 1) return plan;

            long start = Math.Max(0, (long)Math.Floor(t0 * sampleRate));
            long end = Math.Min(totalFrames, (long)Math.Ceiling(t1 * sampleRate));
            long visible = end - start;
            if (visible <= 0) return plan;

            int fpc = (int)Math.Max(1, Math.Round(visible / (double)targetColumns));
            long cols = (visible + fpc - 1) / fpc;
            cols = Math.Min(cols, (totalFrames - start) / fpc);
            if (cols < 1) return plan;

            plan.StartFrame = start;
            plan.FramesPerColumn = fpc;
            plan.Columns = (int)cols;
            plan.StartSeconds = start / (double)sampleRate;
            plan.EndSeconds = (start + cols * fpc) / (double)sampleRate;
            return plan;
        }

        /// <summary>
        /// One STFT frame per column, with frame centres on a regular grid starting at t0.
        /// </summary>
        /// <remarks>
        /// ComputeMagnitudes counts the sample that completes the window, so frame f read
        /// from s0 covers [s0 + f·hop + hop−1, s0 + f·hop + fft+hop−2] and is centred
        /// hop−1 + (fft−1)/2 samples after s0 + f·hop. Starting the read that far before
        /// the wanted centre puts frame 0 exactly on it.
        /// </remarks>
        public static SpectrogramTilePlan PlanSpectrogram(double t0, double t1, int sampleRate,
            long totalFrames, int fftSize, int hopFloor, int targetColumns)
        {
            var plan = new SpectrogramTilePlan();
            if (sampleRate <= 0 || totalFrames <= 0 || fftSize < 2 || targetColumns < 1) return plan;

            double visible = (t1 - t0) * sampleRate;
            if (visible <= 0) return plan;
            int hop = Math.Max(Math.Max(1, hopFloor), (int)(visible / targetColumns));
            long lead = hop - 1 + (fftSize - 1) / 2;

            long c0 = (long)Math.Round(t0 * sampleRate);
            long s0 = c0 - lead;
            if (s0 < 0) { s0 = 0; c0 = lead; }

            // Frames wanted to reach t1, and frames whose whole window still fits the file.
            long wantLast = (long)Math.Floor((Math.Min(t1 * sampleRate, totalFrames) - c0) / hop);
            long fitLast = (totalFrames - s0 - hop - fftSize + 1) / hop;
            long last = Math.Min(wantLast, fitLast);
            if (last < 0) return plan;

            plan.ReadStartFrame = s0;
            plan.FirstCentreFrame = c0;
            plan.Hop = hop;
            plan.Frames = (int)(last + 1);
            plan.StartSeconds = (c0 - hop / 2.0) / sampleRate;
            plan.EndSeconds = (c0 + last * hop + hop / 2.0) / sampleRate;
            return plan;
        }
    }
}
