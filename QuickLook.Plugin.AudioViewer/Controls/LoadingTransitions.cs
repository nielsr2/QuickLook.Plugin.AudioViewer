using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickLook.Plugin.AudioViewer.Audio;
using QuickLook.Plugin.AudioViewer.Settings;

namespace QuickLook.Plugin.AudioViewer.Controls
{
    /// <summary>
    /// The animations that end by turning into the finished spectrogram. That image already
    /// sits underneath, so a transition only opens or fades its own backdrop: what shows
    /// through is the real thing, in its final place. Colours come from the spectrogram's
    /// colormap, whose darkest (or, reversed, lightest) end is the backdrop.
    /// </summary>
    internal sealed partial class LoadingArt
    {
        private const int SampleWidth = 128, SampleHeight = 48;

        private readonly Color[] _map = new Color[256];
        private readonly Dictionary<int, Brush> _brushes = new Dictionary<int, Brush>();
        private Color[] _samples; // the visible image averaged down, top row first

        internal static bool HasTransition(LoadingAnimation kind) => kind >= LoadingAnimation.Stretch;

        /// <summary>What the spectrogram draws for silence.</summary>
        internal Color Backdrop => _map[0];

        internal void SetColormap(SpectrogramColormap map, bool reverse)
        {
            for (int i = 0; i < _map.Length; i++)
            {
                double v = i / (_map.Length - 1.0);
                Colormaps.Sample(map, reverse ? 1 - v : v, out byte r, out byte g, out byte b);
                _map[i] = Color.FromRgb(r, g, b);
            }
            _brushes.Clear();
            UpdateQuietInk();
        }

        /// <summary>Take the colours of the part of the image between two horizontal fractions.</summary>
        internal void SetImage(BitmapSource image, double from, double to)
        {
            _samples = null;
            _haze = _blur = null;
            if (image == null) return;
            int left = (int)(Clamp(from) * (image.PixelWidth - 1));
            int width = Math.Max(1, (int)Math.Ceiling(Clamp(to) * image.PixelWidth) - left);
            width = Math.Min(width, image.PixelWidth - left);
            var row = new byte[width * 4]; // 32-bit BGRA, as SpectrogramGenerator renders
            var sums = new int[SampleWidth * SampleHeight * 4];
            int stepX = Math.Max(1, width / (SampleWidth * 4)), stepY = Math.Max(1, image.PixelHeight / (SampleHeight * 6));
            for (int y = 0; y < image.PixelHeight; y += stepY)
            {
                image.CopyPixels(new Int32Rect(left, y, width, 1), row, row.Length, 0);
                int line = (int)((long)y * SampleHeight / image.PixelHeight) * SampleWidth;
                for (int x = 0; x < width; x += stepX)
                {
                    int s = (line + (int)((long)x * SampleWidth / width)) * 4;
                    for (int c = 0; c < 3; c++) sums[s + c] += row[x * 4 + c];
                    sums[s + 3]++;
                }
            }
            var samples = new Color[SampleWidth * SampleHeight];
            for (int i = 0; i < samples.Length; i++)
            {
                int n = sums[i * 4 + 3];
                samples[i] = n > 0
                    ? Color.FromRgb((byte)(sums[i * 4 + 2] / n), (byte)(sums[i * 4 + 1] / n), (byte)(sums[i * 4] / n))
                    : i % SampleWidth > 0 ? samples[i - 1] : _map[0]; // image narrower than the grid
            }
            _samples = samples;
        }

        /// <param name="q">Transition, 0 (still loading) to 1 (only the spectrogram is left).</param>
        internal void DrawTransition(LoadingAnimation kind, DrawingContext dc, double w, double h, double t, double p, double q)
        {
            switch (kind)
            {
                case LoadingAnimation.Stretch: Stretch(dc, w, h, p, q); break;
                case LoadingAnimation.Prism: Prism(dc, w, h, t, p, q); break;
                case LoadingAnimation.FocusPull: FocusPull(dc, w, h, t, p, q); break;
                case LoadingAnimation.Ridgelines: Ridgelines(dc, w, h, t, p, q); break;
                case LoadingAnimation.Embers: Embers(dc, w, h, t, p, q); break;
            }
        }

        private void Stretch(DrawingContext dc, double w, double h, double p, double q)
        {
            double slot = w / Bars;
            var holes = new List<Rect>();
            var growing = new List<(Rect Bar, double E)>();
            for (int i = 0; i < Bars; i++)
            {
                double e = Smooth(q * 2.2 - i / (double)Bars * 1.2);
                if (e <= 0) break; // the ripple runs left to right
                double a = Math.Max(1, Amps[i] * h * .42), half = a + (h / 2 - a) * e;
                double width = BarWidth(w) + (slot - BarWidth(w)) * e;
                var bar = new Rect(i * slot, h / 2 - half, width, 2 * half);
                holes.Add(bar);
                if (e < 1) growing.Add((bar, e));
            }
            BackdropWithHoles(dc, w, h, holes);
            foreach (var (bar, e) in growing) dc.DrawRectangle(Alpha(1 - e), null, bar);
            for (int i = holes.Count; i < Bars * p; i++) Bar(dc, w, h, i, 1, _wave);
            if (p < 1) dc.DrawRectangle(Map(1, 1), null, new Rect(p * w - 1, 0, 2, h));
        }

        private void Prism(DrawingContext dc, double w, double h, double t, double p, double q)
        {
            const int bands = 9;
            double spread = Smooth(p);
            var holes = new List<Rect>();
            for (int b = 0; b < bands; b++)
            {
                double size = h / bands * Smooth(q * 1.3 - Math.Abs(b - bands / 2) * .06);
                if (size > 0) holes.Add(new Rect(0, h / 2 + ((b + .5) / bands - .5) * h * spread - size / 2, w, size));
            }
            BackdropWithHoles(dc, w, h, holes);

            double fade = 1 - Smooth(q * 1.6);
            if (fade <= 0) return;
            for (int b = 0; b < bands; b++)
            {
                double y = h / 2 + ((b + .5) / bands - .5) * h * spread;
                var line = new List<Point>();
                for (double x = 0; x <= w; x += 3)
                {
                    double a = Amps[Math.Min(Bars - 1, (int)(x / w * Bars))];
                    line.Add(new Point(x, y + Math.Sin(x * (.02 + .03 * (bands - b)) - t * (3 + b * .6)) * (2 + a * h * .045) * (1 - q)));
                }
                Path(dc, Map(.4 + .5 * b / (bands - 1), fade), 2, line); // Turbo turns dark again near 1
            }
        }

        private void FocusPull(DrawingContext dc, double w, double h, double t, double p, double q)
        {
            dc.PushOpacity(1 - Smooth((q - .65) / .35));
            // As the file is read, the tiles halve: 8x3, 16x6, 32x12, 64x24.
            int split = 1 << (int)(Clamp(p) * 3.99), nx = 8 * split, ny = 3 * split;
            var tiles = new Color[nx * ny];
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    double a = Amps[Math.Min(Bars - 1, (int)((i + .5) / nx * Bars))];
                    double v = a * .75 * (j + .5) / ny + .1 + .1 * Math.Sin(t * 2.4 + Hash(i * 37 + j) * Tau);
                    tiles[j * nx + i] = _map[(int)(Clamp(v) * 255)];
                }
            Tiles(dc, tiles, nx, ny, w, h, 1);
            if (q > 0 && _samples != null)
            {
                Tiles(dc, HalfSize(_samples), SampleWidth / 2, SampleHeight / 2, w, h, Smooth(q / .3));
                Tiles(dc, _samples, SampleWidth, SampleHeight, w, h, Smooth((q - .35) / .25));
            }
            dc.Pop();
        }

        private static void Tiles(DrawingContext dc, Color[] colors, int nx, int ny, double w, double h, double opacity)
        {
            if (opacity <= 0) return;
            var pixels = new byte[colors.Length * 4];
            for (int i = 0; i < colors.Length; i++)
            {
                pixels[i * 4] = colors[i].B;
                pixels[i * 4 + 1] = colors[i].G;
                pixels[i * 4 + 2] = colors[i].R;
            }
            // Hard-edged tiles: the scaling mode is honoured on a DrawingGroup, not on a brush.
            var image = BitmapSource.Create(nx, ny, 96, 96, PixelFormats.Bgr32, null, pixels, nx * 4);
            var group = new DrawingGroup { Opacity = opacity };
            RenderOptions.SetBitmapScalingMode(group, BitmapScalingMode.NearestNeighbor);
            group.Children.Add(new ImageDrawing(image, new Rect(0, 0, w, h)));
            group.Freeze();
            dc.DrawDrawing(group);
        }

        private static Color[] HalfSize(Color[] c)
        {
            const int nx = SampleWidth / 2, ny = SampleHeight / 2;
            var half = new Color[nx * ny];
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    int i = 2 * y * SampleWidth + 2 * x;
                    Color a = c[i], b = c[i + 1], d = c[i + SampleWidth], e = c[i + SampleWidth + 1];
                    half[y * nx + x] = Color.FromRgb((byte)((a.R + b.R + d.R + e.R) / 4),
                        (byte)((a.G + b.G + d.G + e.G) / 4), (byte)((a.B + b.B + d.B + e.B) / 4));
                }
            return half;
        }

        private void Ridgelines(DrawingContext dc, double w, double h, double t, double p, double q)
        {
            const int rows = 26;
            FadingBackdrop(dc, w, h, 1 - Smooth(q * 1.4 - .25));
            double keep = 1 - Smooth(q);
            if (keep <= 0) return;
            for (int r = 0; r < rows; r++)
            {
                double y = (r + 1.5) / (rows + 1) * h, rise = Smooth(p * 1.7 - r / (double)rows * .7);
                var line = new List<Point>();
                for (int i = 0; i <= Bars; i++)
                {
                    double middle = Math.Exp(-Math.Pow((i / (double)Bars - .5) * 3.2, 2));
                    double peak = Amps[Math.Min(Bars - 1, i)] * middle * (.4 + .6 * Hash(i * 7 + r * 91)) * h * .22;
                    line.Add(new Point(i * w / Bars, y - (peak + Math.Sin(i * .4 + t * 3 + r) * 1.2) * rise * keep));
                }
                if (q <= 0)
                {
                    // Nearer ridges hide the ones behind.
                    var solid = new List<Point>(line) { new Point(w, y + 3), new Point(0, y + 3) };
                    Fill(dc, Map(0, 1), solid.ToArray());
                }
                Path(dc, Map(.6 + .3 * r / rows, (.45 + .55 * rise) * keep), 1.6, line);
            }
        }

        private void Embers(DrawingContext dc, double w, double h, double t, double p, double q)
        {
            FadingBackdrop(dc, w, h, 1 - Smooth(q * 2 - 1));
            double bars = 1 - Smooth(q * 1.8);
            if (bars > 0)
                for (int i = 0; i < Bars * p; i++) Bar(dc, w, h, i, 1, Alpha(bars));

            var glow = _map[(int)(.6 * 255)];
            for (int k = 0; k < 1500; k++)
            {
                double u = Hash(k);
                if (u > p) continue;
                double life = Mod(t * (.25 + .3 * Hash(k + 5)) + Hash(k * 3), 1);
                double x0 = u * w + Math.Sin(t * 2 + k) * 5;
                double y0 = h / 2 - Amps[Math.Min(Bars - 1, (int)(u * Bars))] * h * .42 * (Hash(k + 2) * 2 - 1) - life * h * .3;
                double u1 = Hash(k * 5 + 1), v1 = Hash(k + 7), e = Smooth(q * 1.7 - Hash(k + 11) * .5);
                double alpha = (1 - life) * (1 - e) + e * (1 - Smooth(q * 3 - 2));
                if (alpha < .04) continue;
                var color = glow;
                if (e > 0 && _samples != null)
                    color = Mix(glow, _samples[(int)(v1 * SampleHeight) * SampleWidth + (int)(u1 * SampleWidth)], e);
                dc.DrawRectangle(Tint(color, alpha), null,
                    new Rect(x0 + (u1 * w - x0) * e, y0 + (v1 * h - y0) * e, 2 + 2 * e, 2 + 2 * e));
            }
        }

        // ---- Backdrop and colours ----

        private void FadingBackdrop(DrawingContext dc, double w, double h, double opacity)
        {
            if (opacity > 0) dc.DrawRectangle(Map(0, opacity), null, new Rect(0, 0, w, h));
        }

        /// <summary>Cover the pane except for some rectangles, which must not overlap.</summary>
        private void BackdropWithHoles(DrawingContext dc, double w, double h, List<Rect> holes)
        {
            var g = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (var c = g.Open())
            {
                Figure(c, new Rect(0, 0, w, h));
                for (int i = 0; i < holes.Count; i++)
                {
                    // Join holes that touch along a whole edge, or a hairline stays between them.
                    var hole = holes[i];
                    while (i + 1 < holes.Count && Touches(hole, holes[i + 1])) hole.Union(holes[++i]);
                    Figure(c, hole);
                }
            }
            g.Freeze();
            dc.DrawGeometry(Map(0, 1), null, g);
        }

        private static bool Touches(Rect a, Rect b)
        {
            const double eps = 1e-6;
            bool sideways = Math.Abs(a.Right - b.Left) < eps && Math.Abs(a.Top - b.Top) < eps && Math.Abs(a.Bottom - b.Bottom) < eps;
            bool stacked = Math.Abs(a.Bottom - b.Top) < eps && Math.Abs(a.Left - b.Left) < eps && Math.Abs(a.Right - b.Right) < eps;
            return sideways || stacked;
        }

        private static void Figure(StreamGeometryContext c, Rect r)
        {
            c.BeginFigure(r.TopLeft, true, true);
            c.LineTo(r.TopRight, false, false);
            c.LineTo(r.BottomRight, false, false);
            c.LineTo(r.BottomLeft, false, false);
        }

        private Brush Map(double v, double alpha) => Tint(_map[(int)(Clamp(v) * 255)], alpha);

        private Brush Tint(Color c, double alpha)
        {
            int key = c.R >> 2 << 18 | c.G >> 2 << 12 | c.B >> 2 << 6 | (int)Math.Round(Clamp(alpha) * 63);
            if (!_brushes.TryGetValue(key, out var brush))
            {
                if (_brushes.Count > 20000) _brushes.Clear();
                brush = Solid(Color.FromArgb((byte)((key & 63) * 255 / 63), c.R, c.G, c.B));
                _brushes[key] = brush;
            }
            return brush;
        }

        private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

        private static double Smooth(double x)
        {
            x = Clamp(x);
            return x * x * (3 - 2 * x);
        }
    }
}
