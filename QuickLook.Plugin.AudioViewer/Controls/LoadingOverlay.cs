using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickLook.Plugin.AudioViewer.Audio;
using QuickLook.Plugin.AudioViewer.Settings;

namespace QuickLook.Plugin.AudioViewer.Controls
{
    /// <summary>
    /// Covers the pane that is still being computed with the chosen loading animation and a
    /// caption. Appears only after a short delay, so quick files don't flash it.
    /// </summary>
    public sealed class LoadingOverlay : FrameworkElement
    {
        internal const string Caption = "Generating spectrogram…";
        internal const double DelaySeconds = 0.2;
        internal const double TransitionSeconds = 0.9;
        // The quiet animations come later, fade in, and take longer to leave.
        internal const double QuietDelaySeconds = 0.5;
        internal const double QuietFadeSeconds = 0.6;
        internal const double QuietTransitionSeconds = 1.2;
        private const double CaptionHeight = 56;

        private static readonly Random Dice = new Random();

        private readonly Stopwatch _clock = new Stopwatch();
        private readonly LoadingArt _art = new LoadingArt();
        private readonly double[] _targetAmps = LoadingArt.PlaceholderAmps();
        private Func<double> _progress;
        private LoadingAnimation _requested;
        private double _lastTime;
        private double _shown;      // eased progress
        private double _finishStart;
        private Brush _background = Brushes.Black;
        private Color _backgroundColor = Colors.Black;
        private Color _ink = Colors.LightGray;

        public LoadingOverlay()
        {
            IsHitTestVisible = false;
            Visibility = Visibility.Collapsed;
            ClipToBounds = true;
            // CompositionTarget.Rendering is static: a handler left behind would root this
            // control, and the whole preview with it.
            Unloaded += (s, e) => Stop();
        }

        public bool IsRunning { get; private set; }

        /// <summary>The load is done and the animation is turning into the spectrogram.</summary>
        public bool IsFinishing { get; private set; }

        /// <summary>What is playing, with Random already resolved.</summary>
        internal LoadingAnimation Current { get; private set; }

        private double Delay => LoadingArt.IsQuiet(Current) ? QuietDelaySeconds : DelaySeconds;
        private double Transition => LoadingArt.IsQuiet(Current) ? QuietTransitionSeconds : TransitionSeconds;

        /// <summary>Where the covered band starts, as a fraction of the height.</summary>
        public double TopFraction { get; set; }

        public void SetTheme(Color wave, Color background, Color dim, Color ink)
        {
            _art.SetColors(wave, dim, ink);
            _background = LoadingArt.Solid(background);
            _backgroundColor = background;
            _ink = ink;
            _art.SetBackground(background);
            InvalidateVisual();
        }

        /// <summary>The spectrogram's colours, which the transitions use.</summary>
        public void SetColormap(SpectrogramColormap map, bool reverse) => _art.SetColormap(map, reverse);

        /// <summary>Start, or keep going if the same choice is already playing.</summary>
        public void Start(LoadingAnimation choice, Func<double> progress)
        {
            if (IsFinishing) Stop(); // a new load began during the last one's transition
            _progress = progress;
            if (IsRunning && choice == _requested) return;
            if (choice == LoadingAnimation.Off) { Stop(); return; }

            _requested = choice;
            Current = Resolve(choice, Dice);
            if (IsRunning) return; // switched mid-load: no new delay
            IsRunning = true;
            _shown = _lastTime = 0;
            _clock.Restart();
            Visibility = Visibility.Visible;
            CompositionTarget.Rendering += OnFrame;
        }

        /// <summary>
        /// The spectrogram is in place underneath: turn into it if this animation can and was
        /// on screen, otherwise just go away.
        /// </summary>
        /// <param name="from">Left edge of the visible part of the image, as a fraction.</param>
        /// <param name="to">Its right edge.</param>
        public void Finish(BitmapSource image, double from, double to)
        {
            if (!IsRunning || IsFinishing) return;
            if (!LoadingArt.HasTransition(Current) || _lastTime < Delay) { Stop(); return; }
            _art.SetImage(image, from, to);
            IsFinishing = true;
            _finishStart = _clock.Elapsed.TotalSeconds;
        }

        public void Stop()
        {
            if (!IsRunning) return;
            IsRunning = IsFinishing = false;
            _art.SetImage(null, 0, 1);
            CompositionTarget.Rendering -= OnFrame;
            _clock.Stop();
            _progress = null;
            Visibility = Visibility.Collapsed;
        }

        internal static LoadingAnimation Resolve(LoadingAnimation choice, Random dice)
        {
            if (choice != LoadingAnimation.Random) return choice;
            int first = (int)LoadingAnimation.Random + 1;
            return (LoadingAnimation)dice.Next(first, Enum.GetValues(typeof(LoadingAnimation)).Length);
        }

        /// <summary>
        /// Use the file's own shape for the part scanned so far (<paramref name="fraction"/>);
        /// the bars beyond it keep a made-up one.
        /// </summary>
        internal void SetWaveform(WaveformData data, double fraction) =>
            LoadingArt.FillAmps(_targetAmps, data, fraction);

        private void OnFrame(object sender, EventArgs e)
        {
            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _lastTime;
            if (dt < 0.015) return; // no point outrunning 60 fps on a fast display
            _lastTime = now;

            if (IsFinishing && now - _finishStart >= Transition) { Stop(); return; }

            double blend = 1 - Math.Exp(-6 * dt);
            if (!IsFinishing) _shown += ((_progress?.Invoke() ?? 0) - _shown) * blend;
            for (int i = 0; i < _targetAmps.Length; i++)
                _art.Amps[i] += (_targetAmps[i] - _art.Amps[i]) * blend;
            if (now >= Delay) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!IsRunning || _lastTime < Delay) return;
            double q = IsFinishing ? Math.Max(0, Math.Min(1, (_lastTime - _finishStart) / Transition)) : 0;
            // The eased progress lags a little; catch up during the first part of the transition.
            double p = _shown + (1 - _shown) * Math.Min(1, q * 4);
            Draw(dc, new Size(ActualWidth, ActualHeight), Current, _lastTime, p, q);
        }

        internal void Draw(DrawingContext dc, Size size, LoadingAnimation kind, double time, double progress,
            double transition = 0, BitmapSource image = null)
        {
            double top = Math.Round(size.Height * TopFraction);
            double w = size.Width, h = size.Height - top;
            if (w < 1 || h < 1) return;
            progress = Math.Max(0, Math.Min(1, progress));
            if (image != null) _art.SetImage(image, 0, 1); // still pictures only; Finish does this live
            if (LoadingArt.IsQuiet(kind))
            {
                double shown = Math.Max(0, Math.Min(1, (time - QuietDelaySeconds) / QuietFadeSeconds));
                dc.PushClip(new RectangleGeometry(new Rect(0, top, w, h)));
                dc.PushTransform(new TranslateTransform(0, top));
                _art.DrawQuiet(kind, dc, w, h, shown, progress, transition);
                dc.Pop();
                // A plate would show as a box on the haze, which is readable without one.
                DrawCaption(dc, w, top, h, _backgroundColor, _ink, shown * (1 - 4 * transition), kind != LoadingAnimation.SoftFocus);
                dc.Pop();
                return;
            }
            if (LoadingArt.HasTransition(kind))
            {
                DrawTransition(dc, kind, top, w, h, time, progress, transition);
                return;
            }
            dc.DrawRectangle(_background, null, new Rect(0, top, w, h));

            double artHeight = h - CaptionHeight;
            if (artHeight >= 40 && w >= 80)
            {
                // The art is drawn for a pane about 420 x 150 and scaled up to this one.
                double scale = Math.Max(0.4, Math.Min(artHeight / 150, w / 420));
                dc.PushClip(new RectangleGeometry(new Rect(0, top, w, artHeight)));
                dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, 0, top));
                _art.Draw(kind, dc, w / scale, artHeight / scale, time, progress);
                dc.Pop();
                dc.Pop();
            }

            DrawCaption(dc, w, top, h, _backgroundColor, _ink, 1);
        }

        // These fill the whole pane, since they end up as the spectrogram that does.
        private void DrawTransition(DrawingContext dc, LoadingAnimation kind, double top, double w, double h,
            double time, double p, double q)
        {
            double scale = Math.Max(0.4, Math.Min(h / 150, w / 420));
            dc.PushClip(new RectangleGeometry(new Rect(0, top, w, h)));
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, 0, top));
            _art.DrawTransition(kind, dc, w / scale, h / scale, time, p, q);
            dc.Pop();

            var ink = LoadingArt.Brightness(_art.Backdrop) < .5 ? Colors.White : Colors.Black;
            DrawCaption(dc, w, top, h, _art.Backdrop, ink, 1 - 2 * q);
            dc.Pop();
        }

        /// <summary>The caption, on a plate in the background's colour that keeps the art off the text.</summary>
        private static void DrawCaption(DrawingContext dc, double w, double top, double h, Color back, Color ink,
            double opacity, bool onPlate = true)
        {
            if (opacity <= 0) return;
#pragma warning disable CS0618 // the pixelsPerDip overload buys nothing for one centred line
            var text = new FormattedText(Caption, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                w < 340 ? 13 : 16, LoadingArt.Solid(ink));
#pragma warning restore CS0618
            double plateW = text.Width + 20, plateH = text.Height + 6;
            double middle = top + Math.Max(h / 2, h - CaptionHeight / 2);
            if (h < 2 * CaptionHeight) middle = top + h / 2;
            var plate = new Rect((w - plateW) / 2, middle - plateH / 2, plateW, plateH);

            dc.PushOpacity(opacity);
            if (onPlate) dc.DrawRoundedRectangle(LoadingArt.Solid(back), null, plate, 4, 4);
            dc.DrawText(text, new Point((w - text.Width) / 2, middle - text.Height / 2));
            dc.Pop();
        }
    }
}
