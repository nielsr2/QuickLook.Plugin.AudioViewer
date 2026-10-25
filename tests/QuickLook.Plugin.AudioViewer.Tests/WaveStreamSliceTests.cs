using System;
using System.IO;
using NAudio.Wave;
using QuickLook.Plugin.AudioViewer.Audio;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    public class WaveStreamSliceTests : IDisposable
    {
        private readonly string _dir;

        public WaveStreamSliceTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), "qlav_slice_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { /* temp cleanup is best effort */ }
        }

        [Fact]
        public void LengthAndReads_StopAtTheSliceEnd()
        {
            var path = TestSignals.WriteSilenceWavPcm16(_dir, 1000, 1.0);
            using (var src = new WaveFileReader(path))
            using (var slice = new WaveStreamSlice(src, 100, 50))
            {
                Assert.Equal(50 * src.BlockAlign, slice.Length);
                var buf = new byte[4096];
                int total = 0, n;
                while ((n = slice.Read(buf, 0, buf.Length)) > 0) total += n;
                Assert.Equal(50 * src.BlockAlign, total);
            }
        }

        // The impulse sits at frame 1234; a slice from 1200 puts it at slice frame 34, and
        // a 10-frames-per-column scan of that slice must put it in column 3.
        [Fact]
        public void WaveformOfASlice_PlacesTheImpulseInTheRightColumn()
        {
            var path = TestSignals.WriteImpulseWav(_dir, 1000, 4000, 1, 1234);
            using (var src = new WaveFileReader(path))
            using (var slice = new WaveStreamSlice(src, 1200, 100))
            {
                var wf = WaveformData.Compute(slice, 10);
                Assert.Equal(10, wf.Columns);
                for (int c = 0; c < 10; c++)
                    Assert.Equal(c == 3, wf.Max[0][c] > 0.5f);
            }
        }

        [Fact]
        public void SliceClampsToTheSourceEnd()
        {
            var path = TestSignals.WriteSilenceWavPcm16(_dir, 1000, 1.0);
            using (var src = new WaveFileReader(path))
            using (var slice = new WaveStreamSlice(src, 900, 500))
                Assert.Equal(100 * src.BlockAlign, slice.Length);
        }

        [Fact]
        public void DisposingTheSlice_LeavesTheSourceOpen()
        {
            var path = TestSignals.WriteSilenceWavPcm16(_dir, 1000, 1.0);
            using (var src = new WaveFileReader(path))
            {
                new WaveStreamSlice(src, 0, 10).Dispose();
                src.Position = 0;
                Assert.True(src.Read(new byte[16], 0, 16) > 0);
            }
        }
    }
}
