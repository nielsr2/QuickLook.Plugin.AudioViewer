using QuickLook.Plugin.AudioViewer.Settings;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    /// <summary>
    /// The settings popup is user-resizable and remembers its size. These pin the
    /// clamping so a remembered size can never put the pane off-screen again.
    /// </summary>
    public class SettingsPaneMetricsTests
    {
        private const double BigScreen = 1380;
        private const double SmallScreen = 400; // shorter than the default height plus its margin

        [Fact]
        public void Width_InRange_IsUnchanged()
        {
            Assert.Equal(500, SettingsPaneMetrics.ClampWidth(500));
        }

        [Fact]
        public void Width_BelowMinimum_ClampsUp()
        {
            Assert.Equal(SettingsPaneMetrics.MinWidth, SettingsPaneMetrics.ClampWidth(10));
            Assert.Equal(SettingsPaneMetrics.MinWidth, SettingsPaneMetrics.ClampWidth(0));
            Assert.Equal(SettingsPaneMetrics.MinWidth, SettingsPaneMetrics.ClampWidth(-500));
        }

        [Fact]
        public void Width_AboveMaximum_ClampsDown()
        {
            Assert.Equal(SettingsPaneMetrics.MaxWidth, SettingsPaneMetrics.ClampWidth(5000));
        }

        [Fact]
        public void Height_InRange_IsUnchanged()
        {
            Assert.Equal(500, SettingsPaneMetrics.ClampHeight(500, BigScreen));
        }

        [Fact]
        public void Height_NeverExceedsTheWorkArea()
        {
            // The bug this guards: a remembered height taller than the screen left the
            // bottom group unreachable.
            double h = SettingsPaneMetrics.ClampHeight(99999, SmallScreen);
            Assert.True(h <= SmallScreen, $"height {h} must fit within work area {SmallScreen}");
        }

        [Fact]
        public void Height_BelowMinimum_ClampsUp()
        {
            Assert.Equal(SettingsPaneMetrics.MinHeight, SettingsPaneMetrics.ClampHeight(10, BigScreen));
        }

        [Fact]
        public void Height_OnAbsurdlyShortScreen_StillReturnsTheMinimum()
        {
            // Degenerate work area must not produce a zero/negative height.
            double h = SettingsPaneMetrics.ClampHeight(400, 50);
            Assert.Equal(SettingsPaneMetrics.MinHeight, h);
        }

        [Fact]
        public void Default_FitsAShortScreen()
            => Assert.Equal(SmallScreen - SettingsPaneMetrics.WorkAreaMargin,
                            SettingsPaneMetrics.ClampHeight(SettingsPaneMetrics.DefaultHeight, SmallScreen));

        [Fact]
        public void Limits_GrowWithTheTextSize_ButNotPastTheScreen()
        {
            Assert.Equal(SettingsPaneMetrics.MinWidth * 1.25, SettingsPaneMetrics.ClampWidth(0, 1.25));
            Assert.Equal(SettingsPaneMetrics.MinHeight * 1.25, SettingsPaneMetrics.ClampHeight(0, BigScreen, 1.25));
            Assert.Equal(SmallScreen - SettingsPaneMetrics.WorkAreaMargin,
                         SettingsPaneMetrics.ClampHeight(9999, SmallScreen, 2));
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(double.NegativeInfinity)]
        public void NonFiniteSizes_FallBackToSomethingUsable(double bad)
        {
            // WPF hands out NaN for an unset Width; a drag must not propagate it.
            double w = SettingsPaneMetrics.ClampWidth(bad);
            double h = SettingsPaneMetrics.ClampHeight(bad, BigScreen);
            Assert.InRange(w, SettingsPaneMetrics.MinWidth, SettingsPaneMetrics.MaxWidth);
            Assert.InRange(h, SettingsPaneMetrics.MinHeight, BigScreen);
        }
    }
}
