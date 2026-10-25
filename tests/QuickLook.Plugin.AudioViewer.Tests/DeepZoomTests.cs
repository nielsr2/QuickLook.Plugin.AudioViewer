using System;
using QuickLook.Plugin.AudioViewer.Audio;
using QuickLook.Plugin.AudioViewer.Settings;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    public class DeepZoomTests
    {
        // The settings combos cast SelectedIndex straight to these enums, so the member
        // values are load-bearing. Append, never reorder.
        [Fact]
        public void EnumValues_ArePinned()
        {
            Assert.Equal(0, (int)TimeZoomMode.Fixed);
            Assert.Equal(1, (int)TimeZoomMode.Overview);
            Assert.Equal(2, (int)TimeZoomMode.Deep);

            Assert.Equal(0, (int)DeepZoomLimit.Millisecond);
            Assert.Equal(1, (int)DeepZoomLimit.TenthMillisecond);
            Assert.Equal(2, (int)DeepZoomLimit.Samples);

            Assert.Equal(0, (int)DeepZoomOverlap.Percent75);
            Assert.Equal(1, (int)DeepZoomOverlap.Percent87);
            Assert.Equal(2, (int)DeepZoomOverlap.Percent94);
        }

        [Fact]
        public void LimitPxPerSec_PerSetting()
        {
            Assert.Equal(1000.0, TimelineZoom.LimitPxPerSec(DeepZoomLimit.Millisecond, 44100), 9);
            Assert.Equal(10000.0, TimelineZoom.LimitPxPerSec(DeepZoomLimit.TenthMillisecond, 44100), 9);
            Assert.Equal(8 * 44100.0, TimelineZoom.LimitPxPerSec(DeepZoomLimit.Samples, 44100), 9);
        }

        [Fact]
        public void DeepMax_ShortFile_IsTheLimit()
            => Assert.Equal(1000.0, TimelineZoom.DeepMaxPxPerSec(1000, 10, 86), 9);

        // A 1-hour file would need a 3.6 M px timeline at 1000 px/s; the width cap wins.
        [Fact]
        public void DeepMax_LongFile_IsCappedByTimelineWidth()
            => Assert.Equal(TimelineZoom.MaxDeepTimelineWidth / 3600.0,
                TimelineZoom.DeepMaxPxPerSec(10000, 3600, 0.24), 9);

        [Fact]
        public void DeepMax_NeverBelowFit()
            => Assert.Equal(500.0, TimelineZoom.DeepMaxPxPerSec(100, 1, 500), 9);

        [Fact]
        public void HopFloor_PerOverlap()
        {
            Assert.Equal(256, DetailTiles.HopFloor(1024, DeepZoomOverlap.Percent75));
            Assert.Equal(128, DetailTiles.HopFloor(1024, DeepZoomOverlap.Percent87));
            Assert.Equal(64, DetailTiles.HopFloor(1024, DeepZoomOverlap.Percent94));
        }

        [Fact]
        public void NeedsDetail_OnlyPastTheOverviewDensity()
        {
            Assert.False(DetailTiles.NeedsDetail(80, 80));
            Assert.False(DetailTiles.NeedsDetail(40, 80));
            Assert.True(DetailTiles.NeedsDetail(100, 80));
            Assert.False(DetailTiles.NeedsDetail(100, 0)); // no overview yet
        }

        [Fact]
        public void PlanWaveform_EvenColumns_CoverTheRange()
        {
            var p = DetailTiles.PlanWaveform(2.0, 3.0, 1000, 10000, 100);
            Assert.False(p.IsEmpty);
            Assert.Equal(2000, p.StartFrame);
            Assert.Equal(10, p.FramesPerColumn);
            Assert.Equal(100, p.Columns);
            Assert.Equal(2.0, p.StartSeconds, 9);
            Assert.Equal(3.0, p.EndSeconds, 9);
        }

        // 1000 frames over 300 columns does not divide; every column must still hold the
        // same number of frames, and the tile must reach the end of the range.
        [Fact]
        public void PlanWaveform_UnevenRange_EqualColumnsReachingTheEnd()
        {
            var p = DetailTiles.PlanWaveform(0.0, 1.0, 1000, 10000, 300);
            Assert.Equal(3, p.FramesPerColumn);
            Assert.True(p.Columns * p.FramesPerColumn >= 1000);
            Assert.Equal(p.StartSeconds + p.Columns * p.FramesPerColumn / 1000.0, p.EndSeconds, 9);
        }

        [Fact]
        public void PlanWaveform_ClampsAtFileEnd()
        {
            var p = DetailTiles.PlanWaveform(9.5, 11.0, 1000, 10000, 100);
            Assert.True(p.StartFrame + (long)p.Columns * p.FramesPerColumn <= 10000);
            Assert.True(p.EndSeconds <= 10.0 + 1e-9);
        }

        // Zoomed past one sample per pixel: one frame per column, fewer columns than pixels.
        [Fact]
        public void PlanWaveform_DeeperThanSamples_OneFramePerColumn()
        {
            var p = DetailTiles.PlanWaveform(1.0, 1.01, 1000, 10000, 900);
            Assert.Equal(1, p.FramesPerColumn);
            Assert.Equal(10, p.Columns);
        }

        [Fact]
        public void PlanWaveform_EmptyRange_IsEmpty()
            => Assert.True(DetailTiles.PlanWaveform(12, 13, 1000, 10000, 100).IsEmpty);

        [Fact]
        public void PlanSpectrogram_HopIsFlooredAndScaledToColumns()
        {
            Assert.Equal(16, DetailTiles.PlanSpectrogram(5, 5.5, 1000, 10000, 64, 16, 50).Hop);  // 10 < floor
            Assert.Equal(40, DetailTiles.PlanSpectrogram(0, 2.0, 1000, 10000, 64, 16, 50).Hop);  // 2000/50
        }

        /// <summary>
        /// The tile reads from ReadStartFrame, so frame f's window is
        /// [s0 + f*hop + hop-1, s0 + f*hop + fft+hop-2] (see SpectrogramFrameAlignmentTests).
        /// An impulse at frame 7's planned centre must peak in frame 7, and frame 7's
        /// column span must contain the impulse's time — otherwise the tile is shifted
        /// against the overview, the playhead and the notes.
        /// </summary>
        [Fact]
        public void PlanSpectrogram_ImpulseAtPlannedCentre_PeaksInThatFrameAndColumn()
        {
            const int sr = 1000, fft = 64, total = 10000;
            var p = DetailTiles.PlanSpectrogram(5.0, 5.5, sr, total, fft, 16, 50);
            Assert.False(p.IsEmpty);

            long impulse = p.FirstCentreFrame + 7L * p.Hop;
            var samples = new float[total];
            samples[impulse] = 1f;
            var slice = new float[total - p.ReadStartFrame];
            Array.Copy(samples, p.ReadStartFrame, slice, 0, slice.Length);

            var frames = SpectrogramGenerator.ComputeMagnitudes(
                new TestSignals.MonoArraySampleProvider(slice, sr), fft, p.Hop, p.Frames, out _);

            int best = -1; double bestE = -1;
            for (int f = 0; f < frames.Length; f++)
            {
                double e = 0;
                foreach (var m in frames[f]) e += m * (double)m;
                if (e > bestE) { bestE = e; best = f; }
            }
            Assert.Equal(7, best);

            double colSec = (p.EndSeconds - p.StartSeconds) / p.Frames;
            double t = impulse / (double)sr;
            Assert.InRange(t, p.StartSeconds + 7 * colSec, p.StartSeconds + 8 * colSec);
        }

        [Fact]
        public void PlanSpectrogram_NearStart_ReadStartIsNotNegative()
        {
            var p = DetailTiles.PlanSpectrogram(0.0, 0.5, 1000, 10000, 64, 16, 50);
            Assert.True(p.ReadStartFrame >= 0);
            Assert.Equal(p.ReadStartFrame + p.Hop - 1 + (64 - 1) / 2, p.FirstCentreFrame);
        }

        // Every planned frame's window must fit inside the file, or ComputeMagnitudes
        // returns fewer frames than planned and the tile's columns stretch out of place.
        [Fact]
        public void PlanSpectrogram_NearEnd_EveryPlannedFrameIsProduced()
        {
            const int sr = 1000, fft = 64, total = 10000;
            var p = DetailTiles.PlanSpectrogram(9.6, 10.5, sr, total, fft, 16, 50);
            Assert.False(p.IsEmpty);
            var slice = new float[total - p.ReadStartFrame];
            var frames = SpectrogramGenerator.ComputeMagnitudes(
                new TestSignals.MonoArraySampleProvider(slice, sr), fft, p.Hop, p.Frames, out _);
            Assert.Equal(p.Frames, frames.Length);
        }
    }
}
