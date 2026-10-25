using QuickLook.Plugin.AudioViewer.Audio;
using QuickLook.Plugin.AudioViewer.Settings;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    /// <summary>
    /// A deep-zoom tile is coloured against the overview's ceiling, not its own peak, so a
    /// quiet passage zoomed into keeps the colours (and the colorbar) of the overview.
    /// </summary>
    public class SpectrogramFixedCeilingTests
    {
        private static float[][] QuietFrame() => new[] { new float[] { 0.01f, 0.01f, 0.01f, 0.01f } };

        private static SpectrogramRenderOptions Opts(AmplitudeScale amp, double? ceiling) => new SpectrogramRenderOptions
        {
            SampleRate = 8000, FftSize = 8, PixelWidth = 1, PixelHeight = 4,
            AmplitudeScale = amp, DbFloor = -90, Ceiling = ceiling
        };

        [Fact]
        public void Decibel_FixedCeiling_IsReportedAndDarkensAQuietTile()
        {
            SpectrogramGenerator.RenderToPixels(QuietFrame(), Opts(AmplitudeScale.Decibel, null),
                out _, out _, out _, out double ownCeiling);
            SpectrogramGenerator.RenderToPixels(QuietFrame(), Opts(AmplitudeScale.Decibel, 0.0),
                out _, out _, out double black, out double fixedCeiling);

            Assert.Equal(-90.0, black, 9);
            Assert.Equal(0.0, fixedCeiling, 9);
            Assert.True(ownCeiling < fixedCeiling); // the tile's own peak would have been brighter
        }

        [Fact]
        public void Linear_FixedCeiling_IsReported()
        {
            SpectrogramGenerator.RenderToPixels(QuietFrame(), Opts(AmplitudeScale.Linear, 2.0),
                out _, out _, out _, out double ceiling);
            Assert.Equal(2.0, ceiling, 9);
        }
    }
}
