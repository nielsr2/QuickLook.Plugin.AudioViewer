using QuickLook.Plugin.AudioViewer.Controls;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    /// <summary>
    /// How many columns WaveformView rasterizes: one per device pixel, never more than
    /// the data has.
    /// </summary>
    public class WaveformViewTargetColumnsTests
    {
        [Fact]
        public void TargetColumns_Fit() => Assert.Equal(860, WaveformView.TargetColumns(860, 1.0, 12000));

        [Fact]
        public void TargetColumns_HiDpi() => Assert.Equal(1290, WaveformView.TargetColumns(860, 1.5, 12000));

        [Fact]
        public void TargetColumns_ZoomedPastData() => Assert.Equal(12000, WaveformView.TargetColumns(20000, 1.0, 12000));

        [Fact]
        public void TargetColumns_Fractional() => Assert.Equal(861, WaveformView.TargetColumns(860.2, 1.0, 12000));
    }
}
