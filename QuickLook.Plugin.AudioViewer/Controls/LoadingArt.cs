using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using QuickLook.Plugin.AudioViewer.Audio;
using QuickLook.Plugin.AudioViewer.Settings;

namespace QuickLook.Plugin.AudioViewer.Controls
{
    /// <summary>
    /// Draws one frame of a loading animation from the time and the progress alone (no state
    /// carried between frames).
    /// </summary>
    internal sealed partial class LoadingArt
    {
        internal const int Bars = 130;
        private const double Tau = Math.PI * 2;
        private const int AlphaSteps = 16;

        private Brush _wave, _dim, _ink;
        private Color _waveColor;
        private readonly Brush[] _waveAlpha = new Brush[AlphaSteps + 1];

        /// <summary>Bar heights, 0..1.</summary>
        internal double[] Amps { get; } = PlaceholderAmps();

        internal LoadingArt()
        {
            SetColors(Colors.DeepSkyBlue, Colors.DimGray, Colors.LightGray);
            SetColormap(SpectrogramColormap.Magma, false);
        }

        internal void SetColors(Color wave, Color dim, Color ink)
        {
            _waveColor = wave;
            _wave = Solid(wave);
            _dim = Solid(dim);
            _ink = Solid(ink);
            for (int i = 0; i <= AlphaSteps; i++)
                _waveAlpha[i] = Solid(Color.FromArgb((byte)(255 * i / AlphaSteps), wave.R, wave.G, wave.B));
        }

        internal static Brush Solid(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        internal static double[] PlaceholderAmps()
        {
            var a = new double[Bars];
            for (int i = 0; i < Bars; i++)
                a[i] = (.12 + .88 * Math.Abs(Math.Sin(i * .09) * Math.Sin(i * .031 + 1))) * (.45 + .55 * Hash(i));
            return a;
        }

        /// <summary>Set the bars covered by the scanned part to the file's peaks, scaled to the loudest.</summary>
        internal static void FillAmps(double[] amps, WaveformData data, double fraction)
        {
            int columns = data?.Columns ?? 0;
            if (columns == 0) return;
            int bars = (int)(amps.Length * Clamp(fraction));
            var peaks = new double[bars];
            double loudest = 0;
            for (int i = 0; i < bars; i++)
            {
                int from = (int)((long)i * columns / amps.Length);
                int to = Math.Max(from + 1, (int)((long)(i + 1) * columns / amps.Length));
                for (int ch = 0; ch < data.ChannelCount; ch++)
                    for (int c = from; c < to && c < columns; c++)
                        peaks[i] = Math.Max(peaks[i], Math.Max(Math.Abs(data.Min[ch][c]), Math.Abs(data.Max[ch][c])));
                loudest = Math.Max(loudest, peaks[i]);
            }
            for (int i = 0; i < bars; i++)
                amps[i] = loudest > 0 ? Math.Max(.02, peaks[i] / loudest) : .02;
        }

        /// <param name="w">Width to fill.</param>
        /// <param name="h">Height to fill; shapes are sized for about 150.</param>
        /// <param name="t">Seconds since the start.</param>
        /// <param name="p">Progress, 0..1.</param>
        internal void Draw(LoadingAnimation kind, DrawingContext dc, double w, double h, double t, double p)
        {
            switch (kind)
            {
                case LoadingAnimation.Scanner: Scanner(dc, w, h, p); break;
                case LoadingAnimation.Pulse: Pulse(dc, w, h, t, p); break;
                case LoadingAnimation.Shimmer: Shimmer(dc, w, h, t, p); break;
                case LoadingAnimation.Stardust: Stardust(dc, w, h, t, p); break;
                case LoadingAnimation.Lissajous: Lissajous(dc, w, h, t, p); break;
                case LoadingAnimation.TapeReels: TapeReels(dc, w, h, t, p); break;
                case LoadingAnimation.Seismograph: Seismograph(dc, w, h, t, p); break;
                case LoadingAnimation.FallingBlocks: FallingBlocks(dc, w, h, p); break;
                case LoadingAnimation.CatOnTheLine: CatOnTheLine(dc, w, h, t, p); break;
                case LoadingAnimation.MicCheck: MicCheck(dc, w, h, t, p); break;
            }
        }

        // ---- Sleek ----

        private void Scanner(DrawingContext dc, double w, double h, double p)
        {
            Wave(dc, w, h, p);
            double x = p * w;
            Line(dc, _dim, 1, x, h / 2, w, h / 2);
            var beam = new LinearGradientBrush(Fade(0), Fade(120), 0);
            beam.Freeze();
            dc.DrawRectangle(beam, null, new Rect(x - 90, 0, 90, h));
            dc.DrawRectangle(_ink, null, new Rect(x - 1, 0, 2, h));
        }

        private void Pulse(DrawingContext dc, double w, double h, double t, double p)
        {
            Wave(dc, w, h, p);
            var line = new List<Point>();
            for (double x = p * w; x <= w; x += 3)
            {
                double u = Mod(x / w - t * .45, 1);
                double envelope = Math.Exp(-Math.Pow((u - .5) * 7, 2));
                line.Add(new Point(x, h / 2 + Math.Sin(x * .09 - t * 9) * envelope * h * .28));
            }
            Path(dc, _wave, 2, line);
        }

        private void Shimmer(DrawingContext dc, double w, double h, double t, double p)
        {
            for (int i = 0; i < Bars; i++)
            {
                if (i < Bars * p) { Bar(dc, w, h, i, 1, _wave); continue; }
                double u = Mod(i / (double)Bars - t * .7, 1.4);
                double gleam = Math.Exp(-Math.Pow((u - .7) * 8, 2));
                double a = h * (.13 + .08 * Math.Sin(i * .35));
                dc.DrawRectangle(Alpha(.14 + .4 * gleam), null, new Rect(i * w / Bars, h / 2 - a, BarWidth(w), 2 * a));
            }
        }

        private void Stardust(DrawingContext dc, double w, double h, double t, double p)
        {
            for (int k = 0; k < 620; k++)
            {
                int i = k % Bars;
                double x0 = Hash(k) * w + Math.Sin(t + k) * 14, y0 = Hash(k * 3 + 1) * h + Math.Cos(t * .8 + k) * 12;
                double x1 = i * w / Bars, y1 = h / 2 + (Hash(k + 9) * 2 - 1) * Amps[i] * h * .42;
                double e = EaseOut((p * 1.35 - i / (double)Bars) * 3);
                dc.DrawRectangle(Alpha(.3 + .7 * e), null, new Rect(x0 + (x1 - x0) * e, y0 + (y1 - y0) * e, 2.4, 2.4));
            }
        }

        // ---- Quirky ----

        private static readonly Brush ScopeGreen = Solid(Color.FromRgb(0x2F, 0xD8, 0x78));
        private static readonly Brush ScopeGlow = Solid(Color.FromArgb(0x38, 0x2F, 0xD8, 0x78));

        private void Lissajous(DrawingContext dc, double w, double h, double t, double p)
        {
            for (int i = 0; i < Bars * p; i++) Bar(dc, w, h, i, 1, ScopeGlow);
            // The vertical frequency glides between whole numbers, so the figure morphs.
            double step = t / 2.5, blend = Clamp((Mod(step, 1) - .6) / .4);
            double f0 = 2 + 2 * (Math.Floor(step) % 3), f1 = 2 + 2 * ((Math.Floor(step) + 1) % 3);
            blend = blend * blend * (3 - 2 * blend);
            var line = new List<Point>();
            for (int k = 0; k <= 260; k++)
            {
                double u = k / 260.0 * Tau;
                double y = Math.Sin(f0 * u) * (1 - blend) + Math.Sin(f1 * u) * blend;
                line.Add(new Point(w / 2 + Math.Sin(3 * u + t) * h * .62, h / 2 + y * h * .4));
            }
            Path(dc, ScopeGlow, 8, line);
            Path(dc, ScopeGreen, 2, line);
        }

        private static readonly Brush Tape = Solid(Color.FromRgb(0x8A, 0x5A, 0x3A));
        private static readonly Brush TapePack = Solid(Color.FromRgb(0x6D, 0x45, 0x2C));
        private static readonly Brush Metal = Solid(Color.FromRgb(0xC9, 0xCC, 0xD2));
        private static readonly Brush Dark = Solid(Color.FromRgb(0x12, 0x13, 0x16));

        private void TapeReels(DrawingContext dc, double w, double h, double t, double p)
        {
            double y = h * .44, left = w * .33, right = w * .67;
            double leftRadius = 16 + 34 * Math.Sqrt(1 - p), rightRadius = 16 + 34 * Math.Sqrt(p);
            Path(dc, Tape, 3, new List<Point>
            {
                new Point(left - leftRadius * .7, y + leftRadius * .7), new Point(w * .42, h - 14),
                new Point(w * .58, h - 14), new Point(right + rightRadius * .7, y + rightRadius * .7)
            });
            Reel(dc, left, y, leftRadius, t);
            Reel(dc, right, y, rightRadius, t);
            dc.DrawRectangle(Metal, null, new Rect(w / 2 - 13, h - 22, 26, 12));
            dc.DrawRectangle(_wave, null, new Rect(w / 2 - 13, h - 6, 26 * p, 3));
        }

        private static void Reel(DrawingContext dc, double x, double y, double radius, double t)
        {
            Disc(dc, TapePack, x, y, radius);
            Disc(dc, Metal, x, y, 15);
            for (int k = 0; k < 3; k++)
            {
                // Negative: the tape leaves and arrives over the outside of both reels.
                double q = -t * 2.2 + k * Tau / 3;
                Disc(dc, Dark, x + Math.Cos(q) * 8, y + Math.Sin(q) * 8, 3.6);
            }
        }

        private static readonly Brush Paper = Solid(Color.FromRgb(0xEF, 0xE9, 0xD9));
        private static readonly Brush PaperGrid = Solid(Color.FromRgb(0xDD, 0xD3, 0xBA));
        private static readonly Brush RedInk = Solid(Color.FromRgb(0xB3, 0x32, 0x2B));
        private static readonly Brush Needle = Solid(Color.FromRgb(0x33, 0x33, 0x33));

        private void Seismograph(DrawingContext dc, double w, double h, double t, double p)
        {
            dc.DrawRectangle(Paper, null, new Rect(0, 0, w, h));
            for (double x = 0; x < w; x += 26) dc.DrawRectangle(PaperGrid, null, new Rect(x, 0, 1, h));
            for (double y = 10; y < h; y += 26) dc.DrawRectangle(PaperGrid, null, new Rect(0, y, w, 1));

            var line = new List<Point> { new Point(0, h / 2) };
            double end = Bars * 3 * p;
            for (int i = 0; i < end; i++)
                line.Add(new Point(i * w / Bars / 3,
                    h / 2 + (i % 2 == 0 ? -1 : 1) * Amps[Math.Min(Bars - 1, i / 3)] * h * .4 * (.5 + .5 * Hash(i))));
            // The needle keeps twitching even while the progress stands still.
            line.Add(new Point(p * w, h / 2 + Math.Sin(t * 31) * Math.Sin(t * 7.3) * h * .16));
            Path(dc, RedInk, 1.3, line);
            var tip = line[line.Count - 1];
            Line(dc, Needle, 3, tip.X + 46, -6, tip.X, tip.Y);
            Disc(dc, Needle, tip.X, tip.Y, 3.5);
        }

        private static readonly Brush[] BlockColors =
        {
            Solid(Color.FromRgb(0x4F, 0xB3, 0xFF)), Solid(Color.FromRgb(0xFF, 0xB8, 0x4F)),
            Solid(Color.FromRgb(0xFF, 0x6B, 0x7D)), Solid(Color.FromRgb(0x5C, 0xCB, 0x86)),
            Solid(Color.FromRgb(0xB9, 0x8C, 0xFF))
        };

        private void FallingBlocks(DrawingContext dc, double w, double h, double p)
        {
            const int columns = 44, rows = 9;
            double size = h * .92 / rows;
            for (int i = 0; i < columns; i++)
            {
                int blocks = 1 + (int)Math.Round(Amps[i * (Bars - 1) / (columns - 1)] * (rows - 1));
                for (int j = 0; j < blocks; j++)
                {
                    double e = Clamp((p * 1.25 - (Hash(i * 7) * .55 + j * .055)) * 7);
                    if (e <= 0) continue;
                    double y = h - (j + 1) * size;
                    dc.DrawRectangle(BlockColors[(i * 3 + j) % 5], null,
                        new Rect(i * w / columns + 1, -size + (y + size) * e * e, Math.Max(1, w / columns - 2), size - 2));
                }
            }
        }

        // ---- Funny ----

        private static readonly Brush Fur = Solid(Color.FromRgb(0xF0, 0xA0, 0x40));

        private void CatOnTheLine(DrawingContext dc, double w, double h, double t, double p)
        {
            double x = p * (w + 40) - 10, y = h / 2, stride = Math.Sin(t * 11);
            for (int i = 0; i < Bars; i++)
            {
                double d = (x - 34 - i * w / Bars) / 60; // how long ago the cat stepped off it
                if (d > 0) Bar(dc, w, h, i, d < 1 ? 1 + Math.Sin(d * 9) * (1 - d) * .6 - (1 - d) * .6 : 1, _wave);
            }
            if (x - 34 < w) Line(dc, _dim, 2, Math.Max(0, x - 34), y, w, y);

            double body = y - 17 - Math.Abs(stride) * 2;
            Leg(dc, x - 15, body, y, stride);
            Leg(dc, x - 10, body, y, -stride);
            Leg(dc, x + 7, body, y, -stride);
            Leg(dc, x + 12, body, y, stride);
            dc.DrawEllipse(Fur, null, new Point(x - 1, body), 19, 8.5);
            Path(dc, Fur, 4, new List<Point>
            {
                new Point(x - 18, body - 2), new Point(x - 27, body - 10),
                new Point(x - 25 + Math.Sin(t * 4) * 5, body - 23)
            });
            Disc(dc, Fur, x + 20, body - 9, 8.5);
            Fill(dc, Fur, new Point(x + 13, body - 13), new Point(x + 14, body - 23), new Point(x + 20, body - 17),
                new Point(x + 26, body - 23), new Point(x + 27, body - 13));
            Disc(dc, Dark, x + 23, body - 10, 1.5);
        }

        private static void Leg(DrawingContext dc, double x, double body, double ground, double swing) =>
            Line(dc, Fur, 3.5, x, body + 4, x + swing * 5, ground - 1);

        private static readonly string[] MicLines = { "check…", "one…", "two…", "is this thing on?" };

        private void MicCheck(DrawingContext dc, double w, double h, double t, double p)
        {
            const double beat = 1.1;
            double x = w * .16, y = h - 16, k = Mod(t, beat), tap = Math.Exp(-k * 7);
            double micX = x + 38, micY = y - 58;
            for (int r = 0; r < 3; r++)
            {
                double u = k - r * .09;
                if (u > 0) SoundArc(dc, Alpha(1 - u * 1.3), micX, micY, 10 + u * 130);
            }
            Line(dc, _dim, 3, micX, y, micX, micY);
            Line(dc, _dim, 3, micX - 10, y, micX + 10, y);
            Disc(dc, Metal, micX, micY, 6);

            Disc(dc, _ink, x, y - 68, 9);
            Line(dc, _ink, 3, x, y - 58, x, y - 26);
            Path(dc, _ink, 3, new List<Point> { new Point(x - 9, y), new Point(x, y - 26), new Point(x + 9, y) });
            Path(dc, _ink, 3, new List<Point> { new Point(x, y - 50), new Point(x - 9, y - 38), new Point(x - 3, y - 28) });
            Path(dc, _ink, 3, new List<Point>
                { new Point(x, y - 50), new Point(x + 17, y - 44), new Point(micX - 14 + tap * 8, micY + 3) });

#pragma warning disable CS0618
            var text = new FormattedText(MicLines[(int)(t / beat) % MicLines.Length], CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), 15, _ink);
#pragma warning restore CS0618
            dc.DrawText(text, new Point(Math.Max(4, x - 26), Math.Max(2, y - 104)));

            dc.PushTransform(new MatrixTransform(.6, 0, 0, 1, w * .38, 0));
            for (int i = 0; i < Bars; i++)
                Bar(dc, w, h, i, i < Bars * p ? 1 : .02, i < Bars * p ? _wave : _dim);
            dc.Pop();
        }

        private static void SoundArc(DrawingContext dc, Brush brush, double x, double y, double radius)
        {
            var arc = new List<Point>();
            for (int i = 0; i <= 12; i++)
            {
                double a = -.7 + 1.4 * i / 12;
                arc.Add(new Point(x + Math.Cos(a) * radius, y + Math.Sin(a) * radius));
            }
            Path(dc, brush, 2, arc);
        }

        // ---- Shapes and maths ----

        private void Wave(DrawingContext dc, double w, double h, double p)
        {
            for (int i = 0; i < Bars * p; i++) Bar(dc, w, h, i, 1, _wave);
        }

        private void Bar(DrawingContext dc, double w, double h, int i, double scale, Brush brush)
        {
            double a = Math.Max(1, Amps[i] * scale * h * .42);
            dc.DrawRectangle(brush, null, new Rect(i * w / Bars, h / 2 - a, BarWidth(w), 2 * a));
        }

        private static double BarWidth(double w) => Math.Max(w / Bars * .5, w / Bars - 1);

        private Brush Alpha(double a) => _waveAlpha[(int)Math.Round(Clamp(a) * AlphaSteps)];

        private Color Fade(byte alpha) => Color.FromArgb(alpha, _waveColor.R, _waveColor.G, _waveColor.B);

        private static Pen RoundPen(Brush brush, double thickness)
        {
            var pen = new Pen(brush, thickness)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Freeze();
            return pen;
        }

        private static void Line(DrawingContext dc, Brush brush, double thickness, double x0, double y0, double x1, double y1) =>
            dc.DrawLine(RoundPen(brush, thickness), new Point(x0, y0), new Point(x1, y1));

        private static void Path(DrawingContext dc, Brush brush, double thickness, List<Point> points)
        {
            if (points.Count > 1) dc.DrawGeometry(null, RoundPen(brush, thickness), Geometry(points, false));
        }

        private static void Fill(DrawingContext dc, Brush brush, params Point[] points) =>
            dc.DrawGeometry(brush, null, Geometry(points, true));

        private static Geometry Geometry(IList<Point> points, bool closed)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(points[0], closed, closed);
                for (int i = 1; i < points.Count; i++) c.LineTo(points[i], true, true);
            }
            g.Freeze();
            return g;
        }

        private static void Disc(DrawingContext dc, Brush brush, double x, double y, double radius) =>
            dc.DrawEllipse(brush, null, new Point(x, y), radius, radius);

        private static double Hash(int i) => Mod(Math.Sin(i * 127.1 + 3) * 43758.5, 1);
        private static double Mod(double a, double n) => a - n * Math.Floor(a / n);
        private static double Clamp(double x) => Math.Max(0, Math.Min(1, x));
        private static double EaseOut(double x) => 1 - Math.Pow(1 - Clamp(x), 3);
    }
}
