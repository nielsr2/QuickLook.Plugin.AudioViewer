using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NAudio.Vorbis;
using NAudio.Wave;
using QuickLook.Plugin.AudioViewer.Audio;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    /// <summary>
    /// stereo-chirp.opus: 4 s; left 0.5·sin(2π(200+150t)t), right 0.25·sin(2π·1000t).
    /// surround-51.opus: 1 s of 0.4-amplitude tones at 200/400/600/50/1000/1200 Hz in WAV
    /// channel order (L R C LFE BL BR).
    /// </summary>
    public class OggOpusReaderTests
    {
        private const int Rate = 48000;

        internal static string Fixture(string name) =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", name);

        private static float[] ReadFrames(WaveStream s, long startFrame, int frames)
        {
            s.Position = startFrame * s.BlockAlign;
            return ReadOn(s, frames);
        }

        private static float[] ReadOn(WaveStream s, int frames)
        {
            var bytes = new byte[frames * s.BlockAlign];
            int done = 0, r;
            while (done < bytes.Length && (r = s.Read(bytes, done, bytes.Length - done)) > 0) done += r;
            Assert.Equal(bytes.Length, done);
            var samples = new float[bytes.Length / 4];
            Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length);
            return samples;
        }

        private static double Chirp(double t) => 0.5 * Math.Sin(2 * Math.PI * (200 + 150 * t) * t);

        private static double RmsError(float[] stereo, long startFrame, Func<double, double> left)
        {
            double sum = 0;
            int n = stereo.Length / 2;
            for (int i = 0; i < n; i++)
            {
                double d = stereo[2 * i] - left((startFrame + i) / (double)Rate);
                sum += d * d;
            }
            return Math.Sqrt(sum / n);
        }

        // One sample of misalignment on the 1.4 kHz end of the chirp is an RMS error of 0.065.
        [Fact]
        public void DecodesTheSourceSignal_AlignedToTheSample()
        {
            using (var r = new OggOpusReader(Fixture("stereo-chirp.opus")))
            {
                Assert.Equal(Rate, r.WaveFormat.SampleRate);
                Assert.Equal(2, r.WaveFormat.Channels);
                Assert.Equal(4L * Rate, r.Length / r.BlockAlign);

                var end = ReadFrames(r, 3 * Rate, Rate / 2);
                double aligned = RmsError(end, 3 * Rate, Chirp);
                Assert.InRange(aligned, 0, 0.02);
                Assert.True(aligned < RmsError(end, 3 * Rate + 1, Chirp));
                Assert.True(aligned < RmsError(end, 3 * Rate - 1, Chirp));
            }
        }

        [Fact]
        public void Seek_MatchesSequentialDecoding()
        {
            using (var r = new OggOpusReader(Fixture("stereo-chirp.opus")))
            {
                var all = ReadFrames(r, 0, 4 * Rate);
                // Backwards, forwards, near page and packet edges, and the very end.
                foreach (int start in new[] { 150000, 0, 1, 311, 9288, 9600, 47999, 100000, 101000, 191000, 5000 })
                {
                    var part = ReadFrames(r, start, 1000);
                    float worst = 0;
                    for (int i = 0; i < part.Length; i++)
                        worst = Math.Max(worst, Math.Abs(part[i] - all[start * 2 + i]));
                    Assert.True(worst < 0.001, $"seek to {start}: off by {worst}");
                }
            }
        }

        [Fact]
        public void Read_StopsAtTheEnd_AndUnalignedPositionsSnapToFrames()
        {
            using (var r = new OggOpusReader(Fixture("stereo-chirp.opus")))
            {
                r.Position = 8 * 100 + 5;
                Assert.Equal(800, r.Position);
                r.Position = r.Length - 80;
                Assert.Equal(80, r.Read(new byte[4096], 0, 4096));
                Assert.Equal(0, r.Read(new byte[4096], 0, 4096));
                r.Position = long.MaxValue;
                Assert.Equal(r.Length, r.Position);
            }
        }

        [Fact]
        public void Surround_IsDeliveredInWavOrder()
        {
            using (var r = new OggOpusReader(Fixture("surround-51.opus")))
            {
                Assert.Equal(6, r.WaveFormat.Channels);
                var samples = ReadFrames(r, Rate / 4, Rate / 2);
                double[] tones = { 200, 400, 600, 50, 1000, 1200 };
                for (int c = 0; c < 6; c++)
                    Assert.Equal(tones[c], tones.OrderByDescending(f => Level(samples, c, 6, f)).First());
            }
        }

        private static double Level(float[] samples, int channel, int channels, double freq)
        {
            double re = 0, im = 0;
            for (int i = channel, n = 0; i < samples.Length; i += channels, n++)
            {
                re += samples[i] * Math.Cos(2 * Math.PI * freq * n / Rate);
                im += samples[i] * Math.Sin(2 * Math.PI * freq * n / Rate);
            }
            return re * re + im * im;
        }

        [Fact]
        public void HeaderGain_IsApplied()
        {
            var bytes = File.ReadAllBytes(Fixture("stereo-chirp.opus"));
            int head = IndexOf(bytes, "OpusHead", 0);
            bytes[head + 16] = 0x00; bytes[head + 17] = 0xFA; // -6 dB in Q7.8
            WithFile(bytes, ".opus", path =>
            {
                using (var plain = new OggOpusReader(Fixture("stereo-chirp.opus")))
                using (var quiet = new OggOpusReader(path))
                {
                    var a = ReadFrames(plain, 10000, 500);
                    var b = ReadFrames(quiet, 10000, 500);
                    for (int i = 0; i < a.Length; i++) Assert.InRange(b[i] - a[i] * 0.50119, -1e-4, 1e-4);
                }
            });
        }

        [Fact]
        public void TruncatedFile_PlaysWhatIsThere()
        {
            var bytes = File.ReadAllBytes(Fixture("stereo-chirp.opus"));
            WithFile(bytes.Take(bytes.Length / 2).ToArray(), ".opus", path =>
            {
                using (var r = new OggOpusReader(path))
                {
                    Assert.InRange(r.TotalTime.TotalSeconds, 1, 3);
                    ReadFrames(r, 0, (int)(r.Length / r.BlockAlign));
                }
            });
        }

        [Fact]
        public void LostPage_BecomesSilence_AndTheRestKeepsItsTime()
        {
            var bytes = File.ReadAllBytes(Fixture("stereo-chirp.opus"));
            var pages = new List<int>();
            for (int i = IndexOf(bytes, "OggS", 0); i >= 0; i = IndexOf(bytes, "OggS", i + 1)) pages.Add(i);
            var cut = bytes.Take(pages[8]).Concat(bytes.Skip(pages[9])).ToArray();
            WithFile(cut, ".opus", path =>
            {
                using (var r = new OggOpusReader(path))
                {
                    Assert.Equal(4L * Rate, r.Length / r.BlockAlign);
                    var all = ReadFrames(r, 0, 4 * Rate);
                    Assert.InRange(RmsError(all.Skip(6 * Rate).ToArray(), 3 * Rate, Chirp), 0, 0.02);

                    int silent = 0;
                    for (int i = 0; i < 4 * Rate; i++)
                        if (all[2 * i] == 0 && all[2 * i + 1] == 0) silent++;
                    Assert.InRange(silent, Rate / 10, Rate / 2);

                    // Reading inside the hole, then backwards within it.
                    int hole = 0;
                    while (all[2 * hole] != 0 || all[2 * hole + 1] != 0
                           || all[2 * hole + 400] != 0 || all[2 * hole + 401] != 0) hole++;
                    Assert.All(ReadFrames(r, hole + 100, 50), v => Assert.Equal(0f, v));
                    Assert.All(ReadFrames(r, hole + 10, 50), v => Assert.Equal(0f, v));
                }
            });
        }

        [Fact]
        public void DamagedBytes_NeverThrow()
        {
            var original = File.ReadAllBytes(Fixture("stereo-chirp.opus"));
            var random = new Random(1);
            for (int round = 0; round < 25; round++)
            {
                var bytes = (byte[])original.Clone();
                for (int i = 0; i < 20; i++) bytes[random.Next(2000, bytes.Length)] = (byte)random.Next(256);
                WithFile(bytes, ".opus", path =>
                {
                    WaveStream r;
                    try { r = AudioReaderFactory.Create(path); }
                    catch (AudioFormatException) { return; } // refused cleanly
                    using (r)
                        ReadFrames(r, 0, (int)Math.Min(4 * Rate, r.Length / r.BlockAlign));
                });
            }
        }

        [Theory]
        [InlineData(0x00, 480)]    // SILK 10 ms
        [InlineData(0x18, 2880)]   // SILK 60 ms
        [InlineData(0x68, 960)]    // hybrid 20 ms
        [InlineData(0x80, 120)]    // CELT 2.5 ms
        [InlineData(0xF9, 1920)]   // CELT 20 ms, two frames
        public void PacketSamples_ReadsTheTocByte(byte toc, int samples) =>
            Assert.Equal(samples, OggOpusReader.PacketSamples(new byte[] { toc, 0 }));

        [Fact]
        public void Factory_PicksTheDecoderByContent_NotByExtension()
        {
            WithFile(File.ReadAllBytes(Fixture("stereo-chirp.opus")), ".ogg", path =>
            {
                using (var r = AudioReaderFactory.Create(path)) Assert.IsType<OggOpusReader>(r);
            });
            using (var r = AudioReaderFactory.Create(Fixture("vorbis-tone.ogg")))
                Assert.IsType<VorbisWaveReader>(r);
        }

        [Fact]
        public void FileInfo_NamesOpusAndTheOriginalRate()
        {
            var bytes = File.ReadAllBytes(Fixture("stereo-chirp.opus"));
            int head = IndexOf(bytes, "OpusHead", 0);
            BitConverter.GetBytes(16000).CopyTo(bytes, head + 12);
            WithFile(bytes, ".opus", path =>
            {
                using (var r = AudioReaderFactory.Create(path))
                {
                    var info = AudioViewerControl.BuildFileInfo(path, r);
                    Assert.Contains("Opus (Ogg)", info);
                    Assert.Contains("48,000 Hz", info);
                    Assert.Contains("16,000 Hz (before encoding)", info);
                }
            });
        }

        [Theory]
        [InlineData(".opus")]
        [InlineData(".ogg")]
        public void Factory_BogusOgg_ThrowsAndReleasesTheFile(string extension) =>
            WithFile(System.Text.Encoding.ASCII.GetBytes("this is not audio"), extension,
                path => Assert.Throws<AudioFormatException>(() => AudioReaderFactory.Create(path)));

        [Theory]
        [InlineData("tone.m4b", 48000)]
        [InlineData("tone.mp2", 48000)]
        [InlineData("tone.amr", 8000)]
        public void MediaFoundationFormats_DecodeTheTone(string name, int sampleRate)
        {
            // GitHub's build machine runs Windows Server, which cannot decode AMR.
            if (name == "tone.amr" && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") return;
            Assert.True(new Plugin().CanHandle(Fixture(name)));
            using (var r = AudioReaderFactory.Create(Fixture(name)))
            {
                Assert.Equal(sampleRate, r.WaveFormat.SampleRate);
                Assert.InRange(r.TotalTime.TotalSeconds, 0.9, 1.2);
                var wave = WaveformData.Compute(r, 10);
                Assert.InRange(wave.Max[0][5], 0.15f, 0.35f);
            }
        }

        [Fact]
        public void AifcExtension_Opens()
        {
            var path = Path.Combine(Path.GetTempPath(), $"aifc_{Guid.NewGuid():N}.aifc");
            try
            {
                using (var w = new AiffFileWriter(path, new WaveFormat(44100, 16, 1)))
                    w.Write(new byte[88200], 0, 88200);
                Assert.True(new Plugin().CanHandle(path));
                using (var r = AudioReaderFactory.Create(path))
                    Assert.InRange(r.TotalTime.TotalSeconds, 0.99, 1.01);
            }
            finally { File.Delete(path); }
        }

        private static int IndexOf(byte[] data, string ascii, int from)
        {
            for (int i = from; i <= data.Length - ascii.Length; i++)
            {
                int k = 0;
                while (k < ascii.Length && data[i + k] == ascii[k]) k++;
                if (k == ascii.Length) return i;
            }
            return -1;
        }

        // Deleting also proves the reader let go of the file.
        private static void WithFile(byte[] bytes, string extension, Action<string> test)
        {
            var path = Path.Combine(Path.GetTempPath(), $"opus_{Guid.NewGuid():N}{extension}");
            File.WriteAllBytes(path, bytes);
            try { test(path); }
            finally { File.Delete(path); }
        }
    }
}
