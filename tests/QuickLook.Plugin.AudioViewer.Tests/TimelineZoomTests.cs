using System;
using QuickLook.Plugin.AudioViewer.Audio;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    public class TimelineZoomTests
    {
        [Fact]
        public void FitPxPerSec_Basic() => Assert.Equal(5.0, TimelineZoom.FitPxPerSec(860, 172), 9);

        [Fact]
        public void FitPxPerSec_ZeroDuration_IsZero() => Assert.Equal(0.0, TimelineZoom.FitPxPerSec(860, 0), 9);

        [Fact]
        public void MaxPxPerSec_MediumFile_IsDataDensity()
            => Assert.Equal(160.0, TimelineZoom.MaxPxPerSec(9600, 60, 860 / 60.0), 9);

        // A 2 s file fitted into 430 px already shows more px/s than it has data for, so
        // there is no room to zoom in: the ceiling collapses onto fit.
        [Fact]
        public void MaxPxPerSec_ShortFile_EqualsFit()
            => Assert.Equal(430.0, TimelineZoom.MaxPxPerSec(800, 2, 430), 9);

        [Fact]
        public void Step_OneNotchIn() => Assert.Equal(100.0, TimelineZoom.Step(80, 120), 9);

        [Fact]
        public void Step_OneNotchOut() => Assert.Equal(80.0, TimelineZoom.Step(100, -120), 9);

        // Precision touchpads send fractions of a notch; they must zoom proportionally.
        [Fact]
        public void Step_HalfNotch() => Assert.Equal(80 * Math.Sqrt(1.25), TimelineZoom.Step(80, 60), 9);

        [Fact]
        public void Clamp_BelowFit_IsFit() => Assert.Equal(5.0, TimelineZoom.Clamp(1, 5, 160), 9);

        [Fact]
        public void Clamp_AboveMax_IsMax() => Assert.Equal(160.0, TimelineZoom.Clamp(500, 5, 160), 9);

        // The time under the cursor is (100 + 300) / 10 = 40 s; at 20 px/s it sits at
        // x = 800, so keeping it at viewport x 300 needs offset 500.
        [Fact]
        public void AnchoredOffset_KeepsTimeUnderCursor()
            => Assert.Equal(500.0, TimelineZoom.AnchoredOffset(10, 20, 300, 100, 10000, 860), 9);

        [Fact]
        public void AnchoredOffset_ClampsLeft()
            => Assert.Equal(0.0, TimelineZoom.AnchoredOffset(20, 10, 50, 0, 5000, 860), 9);

        [Fact]
        public void AnchoredOffset_ClampsRight()
            => Assert.Equal(9140.0, TimelineZoom.AnchoredOffset(10, 20, 860, 4140, 10000, 860), 9);

        [Fact]
        public void AnchoredOffset_TimelineNarrowerThanViewport_IsZero()
            => Assert.Equal(0.0, TimelineZoom.AnchoredOffset(10, 20, 300, 100, 500, 860), 9);
    }
}
