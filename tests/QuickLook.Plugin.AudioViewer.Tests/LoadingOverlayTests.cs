using System;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickLook.Plugin.AudioViewer.Audio;
using QuickLook.Plugin.AudioViewer.Controls;
using QuickLook.Plugin.AudioViewer.Settings;
using Xunit;

namespace QuickLook.Plugin.AudioViewer.Tests
{
    public class LoadingOverlayTests
    {
        private static readonly LoadingAnimation[] Drawn = Enum.GetValues(typeof(LoadingAnimation))
            .Cast<LoadingAnimation>().Where(a => a > LoadingAnimation.Random).ToArray();

        [Fact]
        public void EnumOrder_IsLoadBearingForTheSettingsCombo() =>
            Assert.Equal(new[] { "Off", "Random", "Scanner", "Pulse", "Shimmer", "Stardust", "Lissajous", "TapeReels",
                "Seismograph", "FallingBlocks", "CatOnTheLine", "MicCheck", "Stretch", "Prism", "FocusPull",
                "Ridgelines", "Embers", "Horizon", "SoftFocus", "LowHills", "SettlingDust" }, Enum.GetNames(typeof(LoadingAnimation)));

        [Fact]
        public void Random_ReachesEveryAnimation_AndNeverOffOrItself()
        {
            var dice = new Random(1);
            var seen = Enumerable.Range(0, 1000)
                .Select(_ => LoadingOverlay.Resolve(LoadingAnimation.Random, dice)).Distinct().OrderBy(a => a);
            Assert.Equal(Drawn, seen);
            Assert.Equal(LoadingAnimation.Pulse, LoadingOverlay.Resolve(LoadingAnimation.Pulse, dice));
        }

        [Fact]
        public void EveryAnimation_DrawsMoves_AndStaysBelowTheWaveformStrip() => OnSta(() =>
        {
            var overlay = new LoadingOverlay { TopFraction = 0.2 };
            foreach (var kind in Drawn)
            {
                byte[] a = Render(overlay, kind, 1.0, 0.3, 700, 400), b = Render(overlay, kind, 2.3, 0.7, 700, 400);
                Assert.True(!a.SequenceEqual(b), kind + " does not move");
                Assert.True(a.Take(700 * 4 * 80).All(v => v == 0), kind + " drew over the waveform strip");
                Assert.True(a.Skip(700 * 4 * 80).Any(v => v != 0 && v != 255), kind + " drew nothing");
            }
        });

        [Fact]
        public void OddSizesAndProgress_DoNotThrow() => OnSta(() =>
        {
            var overlay = new LoadingOverlay();
            foreach (var kind in Drawn)
                foreach (var (w, h) in new[] { (1, 1), (60, 300), (300, 60), (2000, 100), (100, 1200) })
                    foreach (double p in new[] { -1, 0, 0.5, 1, 2 })
                        Render(overlay, kind, 0, p, w, h);
        });

        [Fact]
        public void StartAndStop_ControlVisibility() => OnSta(() =>
        {
            var overlay = new LoadingOverlay();
            overlay.Start(LoadingAnimation.Off, () => 0);
            Assert.False(overlay.IsRunning);
            overlay.Start(LoadingAnimation.Random, () => 0);
            Assert.Equal(Visibility.Visible, overlay.Visibility);
            var picked = overlay.Current;
            overlay.Start(LoadingAnimation.Random, () => 0.5); // same load, later phase
            Assert.Equal(picked, overlay.Current);
            overlay.Start(LoadingAnimation.Off, () => 0);      // switched off mid-load
            Assert.False(overlay.IsRunning);
            Assert.Equal(Visibility.Collapsed, overlay.Visibility);
        });

        [Fact]
        public void FillAmps_UsesTheFileOnlyWhereItWasScanned()
        {
            var peaks = Enumerable.Range(0, 1300).Select(i => i < 650 ? 0.25f : 0.5f).ToArray();
            var data = WaveformData.FromChannels(new[] { peaks.Select(v => -v).ToArray() }, new[] { peaks });
            var amps = LoadingArt.PlaceholderAmps();
            double untouched = amps[100];
            LoadingArt.FillAmps(amps, data, 0.6);
            Assert.Equal(0.5, amps[0], 5);
            Assert.Equal(1.0, amps[70], 5);
            Assert.Equal(untouched, amps[100]);
        }

        [Fact]
        public void ProgressStream_FollowsReading_AndScansTheSame()
        {
            var wav = TestSignals.WriteSineWavPcm16(Path.GetTempPath(), 44100, 1.0, channels: 2);
            try
            {
                WaveformData plain, tracked;
                using (var s = AudioReaderFactory.Create(wav)) plain = WaveformData.Compute(s, 100);
                using (var s = new ProgressStream(AudioReaderFactory.Create(wav)))
                {
                    Assert.Equal(0, s.Fraction);
                    s.Read(new byte[s.Length / 2], 0, (int)(s.Length / 2));
                    Assert.Equal(0.5, s.Fraction, 3);
                    s.Position = 0;
                    tracked = WaveformData.Compute(s, 100);
                    Assert.Equal(1, s.Fraction);
                }
                Assert.Equal(plain.Max[0], tracked.Max[0]);
            }
            finally { File.Delete(wav); } // the wrapper closed the file
        }

        [Fact]
        public void Transitions_StartOpaque_AndEndWithNothingInTheWay() => OnSta(() =>
        {
            foreach (var kind in Drawn.Where(LoadingArt.HasTransition))
            {
                byte[] start = Render(new LoadingOverlay(), kind, 2, 1, 700, 400, 0);
                byte[] end = Render(new LoadingOverlay(), kind, 2, 1, 700, 400, 1);
                for (int i = 3; i < start.Length; i += 4)
                {
                    // 254, not 255: blending the caption plate can round down a step.
                    Assert.True(start[i] >= 254, kind + " shows the pane too early: alpha " + start[i]);
                    Assert.True(end[i] == 0, kind + " leaves something over the spectrogram");
                }
            }
        });

        [Theory]
        [InlineData(LoadingAnimation.Prism)]
        [InlineData(LoadingAnimation.FocusPull)]
        public void Transitions_LookDifferentInEveryColormap(LoadingAnimation kind) => OnSta(() =>
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (SpectrogramColormap map in Enum.GetValues(typeof(SpectrogramColormap)))
                foreach (bool reverse in new[] { false, true })
                {
                    var overlay = new LoadingOverlay();
                    overlay.SetColormap(map, reverse);
                    var pixels = Render(overlay, kind, 1, 0.6, 300, 200);
                    Assert.True(seen.Add(Convert.ToBase64String(pixels)), $"{map} reverse={reverse} repeats another");
                    if (kind != LoadingAnimation.Prism) continue;
                    Colormaps.Sample(map, reverse ? 1 : 0, out byte r, out byte g, out byte b);
                    Assert.Equal(new[] { b, g, r }, pixels.Take(3)); // corner: the spectrogram's silence
                }
        });

        [Theory]
        [InlineData("#FF1E1E1E")]
        [InlineData("#FFF5F5F5")]
        public void QuietTint_FollowsTheColormap_AndIsEquallyVisibleInBothThemes(string background)
        {
            var back = (Color)ColorConverter.ConvertFromString(background);
            var art = new LoadingArt();
            art.SetBackground(back);
            var seen = new System.Collections.Generic.HashSet<Color>();
            foreach (SpectrogramColormap map in Enum.GetValues(typeof(SpectrogramColormap)))
            {
                art.SetColormap(map, false);
                Assert.True(seen.Add(art.QuietInk), map + " looks like another colormap");
                foreach (bool reverse in new[] { false, true })
                {
                    art.SetColormap(map, reverse);
                    double step = Math.Abs(LoadingArt.Brightness(art.QuietInk) - LoadingArt.Brightness(back));
                    Assert.InRange(step, LoadingArt.QuietStep - .01, LoadingArt.QuietStep + .01);
                }
            }
        }

        [Fact]
        public void QuietAnimations_MoveOnlyWithTheProgress_OnTheThemesBackground() => OnSta(() =>
        {
            foreach (var kind in Drawn.Where(LoadingArt.IsQuiet))
            {
                var overlay = new LoadingOverlay();
                overlay.SetTheme(Colors.Blue, Colors.WhiteSmoke, Colors.Gray, Colors.DimGray);
                byte[] a = Render(overlay, kind, 2, .5, 500, 300);
                Assert.True(a.SequenceEqual(Render(overlay, kind, 7.3, .5, 500, 300)), kind + " moves by itself");
                Assert.True(!a.SequenceEqual(Render(overlay, kind, 2, .7, 500, 300)), kind + " ignores the progress");
                // The corner; Soft focus tints the whole pane, but only slightly.
                double corner = LoadingArt.Brightness(Color.FromRgb(a[2], a[1], a[0]));
                Assert.True(corner > .88, kind + " is not on the light background: " + corner);
            }
        });

        [Fact]
        public void Finish_BeforeAnythingWasShown_JustStops() => OnSta(() =>
        {
            var overlay = new LoadingOverlay();
            overlay.Start(LoadingAnimation.Prism, () => 1);
            overlay.Finish(null, 0, 1);
            Assert.False(overlay.IsRunning);
            Assert.False(overlay.IsFinishing);
        });

        [Fact]
        public void SetImage_CopesWithAnyVisibleRange() => OnSta(() =>
        {
            var art = new LoadingArt();
            foreach (var (w, from, to) in new[] { (1, 0.0, 1.0), (50, .2, .3), (5000, .999, 1.0), (5000, 0, 1.0), (300, 1.0, 1.5) })
            {
                var image = BitmapSource.Create(w, 512, 96, 96, PixelFormats.Bgra32, null, new byte[w * 512 * 4], w * 4);
                art.SetImage(image, from, to);
            }
        });

        // Set LOADING_SHEET to a file path to save a picture of every animation for review.
        [Fact]
        public void ContactSheet() => OnSta(() =>
        {
            var target = Environment.GetEnvironmentVariable("LOADING_SHEET");
            if (string.IsNullOrEmpty(target)) return;
            const int w = 480, h = 270;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                for (int i = 0; i < Drawn.Length; i++)
                {
                    dc.PushTransform(new TranslateTransform(i % 3 * (w + 8), i / 3 * (h + 8)));
                    new LoadingOverlay().Draw(dc, new Size(w, h), Drawn[i], 2.45, 0.55);
                    dc.Pop();
                }
            SavePng(visual, 3 * (w + 8), (Drawn.Length + 2) / 3 * (h + 8), target);

            // Second picture: each transition over time, then Prism and Focus pull per colormap.
            var frames = SpectrogramGenerator.ComputeMagnitudes(
                new TestSignals.MonoArraySampleProvider(Enumerable.Range(0, 200000).Select(i =>
                    (float)(Enumerable.Range(1, 7).Sum(k => Math.Sin(i * k * (.04 + .008 * Math.Sin(i / 24000.0))) / k)
                        * Math.Abs(Math.Sin(i / 9000.0)) * .3)).ToArray()), 1024, 256, 5000, out _);
            const int sw = 240, sh = 150;
            var moments = new[] { (.3, 0.0), (.8, 0.0), (1, .2), (1, .45), (1, .75) };
            var maps = (SpectrogramColormap[])Enum.GetValues(typeof(SpectrogramColormap));
            visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                void Cell(int col, int row, LoadingAnimation kind, SpectrogramColormap map, double p, double q)
                {
                    var image = SpectrogramGenerator.Render(frames, new SpectrogramRenderOptions
                    {
                        SampleRate = 44100, FftSize = 1024, PixelWidth = 480, PixelHeight = 300, Colormap = map,
                        FrequencyScale = FrequencyScale.Linear, AmplitudeScale = AmplitudeScale.Decibel,
                        Gamma = 1, DbFloor = -70, MaxFrequencyHz = 5000
                    });
                    dc.PushTransform(new TranslateTransform(col * (sw + 6), row * (sh + 6)));
                    dc.DrawImage(image, new Rect(0, 0, sw, sh));
                    var overlay = new LoadingOverlay();
                    overlay.SetColormap(map, false);
                    overlay.Draw(dc, new Size(sw, sh), kind, 2.4, p, q, image);
                    dc.Pop();
                }
                int line = 0;
                foreach (var kind in Drawn.Where(LoadingArt.HasTransition))
                {
                    for (int i = 0; i < moments.Length; i++) Cell(i, line, kind, SpectrogramColormap.Magma, moments[i].Item1, moments[i].Item2);
                    line++;
                }
                foreach (var kind in new[] { LoadingAnimation.Prism, LoadingAnimation.FocusPull })
                {
                    for (int i = 0; i < maps.Length; i++) Cell(i, line, kind, maps[i], .8, 0);
                    for (int i = 0; i < maps.Length; i++) Cell(i, line + 1, kind, maps[i], 1, .4);
                    line += 2;
                }
            }
            SavePng(visual, 7 * (sw + 6), 13 * (sh + 6), Path.ChangeExtension(target, ".transitions.png"));

            // Third picture: the quiet ones in both themes, over time, at a real pane size.
            const int qw = 600, qh = 300;
            var quiet = Drawn.Where(LoadingArt.IsQuiet).ToArray();
            visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                for (int row = 0; row < quiet.Length * 2; row++)
                {
                    var map = row % 2 == 0 ? SpectrogramColormap.Magma : SpectrogramColormap.Viridis;
                    var image = SpectrogramGenerator.Render(frames, new SpectrogramRenderOptions
                    {
                        SampleRate = 44100, FftSize = 1024, PixelWidth = 600, PixelHeight = 300, Colormap = map,
                        FrequencyScale = FrequencyScale.Linear, AmplitudeScale = AmplitudeScale.Decibel,
                        Gamma = 1, DbFloor = -70, MaxFrequencyHz = 5000
                    });
                    for (int i = 0; i < moments.Length; i++)
                    {
                        var overlay = new LoadingOverlay();
                        overlay.SetTheme(Colors.Blue, row % 2 == 0 ? Color.FromRgb(30, 30, 30) : Color.FromRgb(245, 245, 245),
                            Colors.Gray, row % 2 == 0 ? Color.FromRgb(187, 187, 187) : Color.FromRgb(85, 85, 85));
                        overlay.SetColormap(map, false);
                        dc.PushTransform(new TranslateTransform(i * (qw + 6), row * (qh + 6)));
                        dc.DrawImage(image, new Rect(0, 0, qw, qh));
                        overlay.Draw(dc, new Size(qw, qh), quiet[row / 2], 2.4, moments[i].Item1, moments[i].Item2, image);
                        dc.Pop();
                    }
                }
            SavePng(visual, 5 * (qw + 6), 8 * (qh + 6), Path.ChangeExtension(target, ".quiet.png"));
        });

        private static void SavePng(Visual visual, int width, int height, string path)
        {
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(path)) png.Save(fs);
        }

        private static byte[] Render(LoadingOverlay overlay, LoadingAnimation kind, double t, double p, int w, int h, double q = 0)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) overlay.Draw(dc, new Size(w, h), kind, t, p, q);
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            var pixels = new byte[w * h * 4];
            bmp.CopyPixels(pixels, w * 4, 0);
            return pixels;
        }

        internal static void OnSta(Action test)
        {
            Exception error = null;
            var thread = new Thread(() => { try { test(); } catch (Exception ex) { error = ex; } });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
        }
    }
}
