using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    /// <summary>
    /// The waveform is computed at 160 px/s (twice the spectrogram's timeline density), so
    /// short and medium files have real detail to zoom into; bounded like the timeline.
    /// </summary>
    public class WaveformColumnsTests
    {
        [Fact]
        public void WaveformColumns_MediumFile_Is160PxPerSec()
            => Assert.Equal(9600, AudioViewerControl.WaveformColumns(60));

        [Fact]
        public void WaveformColumns_ShortFile_FloorsAt800()
            => Assert.Equal(800, AudioViewerControl.WaveformColumns(2));

        [Fact]
        public void WaveformColumns_LongFile_CapsAt12000()
            => Assert.Equal(12000, AudioViewerControl.WaveformColumns(3600));
    }
}
