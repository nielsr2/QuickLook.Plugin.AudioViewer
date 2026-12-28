using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickLook.Plugin.AudioViewer.Settings;

namespace QuickLook.Plugin.AudioViewer.Controls
{
    /// <summary>
    /// The quiet animations: faint, moved only by the progress, never by the clock. They are
    /// drawn on the theme's background in a muted tint of the colormap, and fade into the
    /// spectrogram underneath. Unlike the others they use real sizes, not scaled ones, so a
    /// hairline stays a hairline in a large pane.
    /// </summary>
    internal sealed partial class LoadingArt
    {
        /// <summary>How far the tint's brightness is from the background's, 0..1.</summary>
        internal const double QuietStep = .2;

        private Color _background = Colors.Black;
        private BitmapSource _haze, _blur; // the visible image, very and slightly blurred

        internal static bool IsQuiet(LoadingAnimation kind) => kind >= LoadingAnimation.Horizon;

        /// <summary>The colormap's hue, equally visible for every colormap and either theme.</summary>
        internal Color QuietInk { get; private set; }

        internal void SetBackground(Color background)
        {
            _background = background;
            UpdateQuietInk();
        }

        private void UpdateQuietInk()
        {
            double back = Brightness(_background);
            Color far = back < .5 ? Colors.White : Colors.Black, c = _map[140];
            // Move the hue clear of the background first, or a small step could not be reached.
            for (int i = 0; i < 20 && Math.Abs(Brightness(c) - back) < .48; i++) c = Mix(c, far, .1);
            QuietInk = Mix(_background, c, QuietStep / Math.Abs(Brightness(c) - back));
        }

        internal static double Brightness(Color c) => (c.R * .3 + c.G * .59 + c.B * .11) / 255;

        /// <param name="shown">Fade-in of the art, 0..1.</param>
        /// <param name="q">Transition, 0 (still loading) to 1 (only the spectrogram is left).</param>
        internal void DrawQuiet(LoadingAnimation kind, DrawingContext dc, double w, double h, double shown, double p, double q)
        {
            if (q >= 1) return;
            // Before the transition the backdrop fades in too, over whatever was there. During
            // it, it must be solid: the new image is already underneath.
            double cover = q > 0 ? 1 : shown;
            switch (kind)
            {
                case LoadingAnimation.Horizon: Horizon(dc, w, h, cover, shown, p, q); break;
                case LoadingAnimation.SoftFocus: SoftFocus(dc, w, h, cover, shown, p, q); break;
                case LoadingAnimation.LowHills: LowHills(dc, w, h, cover, shown, p, q); break;
                case LoadingAnimation.SettlingDust: SettlingDust(dc, w, h, cover, shown, p, q); break;
            }
        }

        private void Horizon(DrawingContext dc, double w, double h, double cover, double shown, double p, double q)
        {
            dc.DrawRectangle(Plain(_background, cover * (1 - Smooth(q))), null, new Rect(0, 0, w, h));

            double line = shown * (1 - Smooth(q * 2)), y = Math.Round(h / 2) - 1;
            dc.DrawRectangle(Plain(QuietInk, .4 * line), null, new Rect(0, y, w, 2));
            dc.DrawRectangle(Plain(QuietInk, line), null, new Rect(0, y, w * p, 2));
        }

        private void SoftFocus(DrawingContext dc, double w, double h, double cover, double shown, double p, double q)
        {
            dc.PushOpacity(1 - Smooth((q - .55) / .45));
            var pane = new Rect(0, 0, w, h);
            dc.DrawRectangle(Plain(_background, cover), null, pane);
            // One flat tint: patches, and fades towards the top and bottom, drew attention.
            dc.DrawRectangle(Plain(QuietInk, shown * (.1 + .3 * Smooth(p))), null, pane);
            if (q > 0 && _samples != null)
            {
                if (_haze == null)
                {
                    _haze = Blurred(_samples, 5);
                    _blur = Blurred(_samples, 1.3);
                }
                Picture(dc, _haze, pane, Smooth(q / .7));
                Picture(dc, _blur, pane, Smooth((q - .3) / .45));
            }
            dc.Pop();
        }

        private void LowHills(DrawingContext dc, double w, double h, double cover, double shown, double p, double q)
        {
            dc.DrawRectangle(Plain(_background, cover * (1 - Smooth(q))), null, new Rect(0, 0, w, h));
            const int rows = 7, steps = 130;
            double keep = 1 - Smooth(q * 1.3);
            if (keep <= 0) return;
            for (int r = 0; r < rows; r++)
            {
                double y = (r + 1.2) / (rows + .7) * h;
                var line = new List<Point>();
                for (int i = 0; i <= steps; i++)
                {
                    double rise = .5 + .3 * Math.Sin(i * .075 + r * 1.9) + .2 * Math.Sin(i * .17 + r * .8);
                    line.Add(new Point(i * w / steps, y - rise * h * .13 * Smooth(p) * keep));
                }
                Path(dc, Plain(QuietInk, shown * keep), 1.3, line);
            }
        }

        private void SettlingDust(DrawingContext dc, double w, double h, double cover, double shown, double p, double q)
        {
            dc.DrawRectangle(Plain(_background, cover * (1 - Smooth(q * 1.15 - .15))), null, new Rect(0, 0, w, h));
            double keep = shown * (1 - Smooth(q * 1.6 - .6)), colored = Smooth(q * 1.2);
            int dots = (int)Math.Max(150, Math.Min(2000, w * h / 300));
            for (int k = 0; k < dots; k++)
            {
                double a = keep * Smooth((p * 1.12 - Hash(k * 3 + 1)) / .12);
                if (a < .02) continue;
                double u = Hash(k * 5 + 2), v = Hash(k * 7 + 9);
                var color = colored > 0 && _samples != null
                    ? Mix(QuietInk, _samples[(int)(v * SampleHeight) * SampleWidth + (int)(u * SampleWidth)], colored)
                    : QuietInk;
                dc.DrawRectangle(Tint(color, a), null, new Rect(u * w - 1.5, v * h - 1.5, 3, 3));
            }
        }

        private static Color Faded(Color c, double opacity) =>
            Color.FromArgb((byte)Math.Round(255 * Clamp(opacity)), c.R, c.G, c.B);

        /// <summary>An exact colour; <see cref="Tint"/> rounds, which would show in a large area.</summary>
        private static Brush Plain(Color c, double opacity) => Solid(Faded(c, opacity));

        private static void Picture(DrawingContext dc, BitmapSource image, Rect pane, double opacity)
        {
            if (opacity <= 0) return;
            dc.PushOpacity(opacity);
            dc.DrawImage(image, pane);
            dc.Pop();
        }

        private static BitmapSource Blurred(Color[] c, double sigma)
        {
            int reach = (int)Math.Ceiling(sigma * 2.5);
            var weights = new double[2 * reach + 1];
            double total = 0;
            for (int k = -reach; k <= reach; k++) total += weights[k + reach] = Math.Exp(-k * k / (2 * sigma * sigma));

            var from = new double[c.Length * 4]; // B, G, R, unused: the order Bgr32 wants
            for (int i = 0; i < c.Length; i++)
            {
                from[i * 4] = c[i].B;
                from[i * 4 + 1] = c[i].G;
                from[i * 4 + 2] = c[i].R;
            }
            foreach (bool sideways in new[] { true, false })
            {
                var to = new double[from.Length];
                for (int y = 0; y < SampleHeight; y++)
                    for (int x = 0; x < SampleWidth; x++)
                        for (int k = -reach; k <= reach; k++)
                        {
                            int sx = sideways ? Math.Max(0, Math.Min(SampleWidth - 1, x + k)) : x;
                            int sy = sideways ? y : Math.Max(0, Math.Min(SampleHeight - 1, y + k));
                            for (int b = 0; b < 3; b++)
                                to[(y * SampleWidth + x) * 4 + b] += from[(sy * SampleWidth + sx) * 4 + b] * weights[k + reach] / total;
                        }
                from = to;
            }
            var pixels = new byte[from.Length];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)Math.Min(255, Math.Round(from[i]));
            var image = BitmapSource.Create(SampleWidth, SampleHeight, 96, 96, PixelFormats.Bgr32, null, pixels, SampleWidth * 4);
            image.Freeze();
            return image;
        }
    }
}
