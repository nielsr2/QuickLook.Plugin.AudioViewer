using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickLook.Plugin.AudioViewer.Audio;

namespace QuickLook.Plugin.AudioViewer.Controls
{
    /// <summary>Renders one waveform lane per channel, stacked top to bottom.</summary>
    public sealed class WaveformView : FrameworkElement
    {
        /// <summary>Fixed height per channel lane, in device-independent pixels.</summary>
        public const double LaneHeight = 28.0;

        private WaveformData _waveform;
        private double _playheadFraction;
        private bool _dragging;

        // The lane waveforms are rasterized off-thread into a single ARGB bitmap
        // (1px per column, channels*lanePixelHeight tall) and blitted, replacing the
        // former per-column DrawLine vector cache. A playhead-only invalidation
        // (every timer tick, ~30 Hz) then just re-blits the cached bitmap plus the
        // cheap playhead/separator vectors — no waveform re-rasterization.
        private ImageSource _waveBitmap;

        // Rebuild key: the bitmap is valid only for the WaveformData reference, the integer
        // lanePixelHeight, the gain AND the column count it was rasterized at. The column
        // count follows the on-screen width (see TargetColumns): when the timeline is zoomed
        // out below the data density, the data is peak-downsampled to one column per device
        // pixel rather than letting the nearest-neighbour blit silently drop columns, which
        // would make thin transients vanish. The "requested" key is what the most recently
        // spawned rebuild is building for, used to avoid spawning a duplicate rebuild every
        // OnRender while one is already in flight for the same key.
        private WaveformData _requestedWaveform;   // last-requested key (waveform ref)
        private int _requestedLanePx = -1;         // last-requested key (lanePixelHeight)
        private int _requestedCols = -1;           // last-requested key (rasterized columns)
        private double _requestedGain = double.NaN; // last-requested key (vertical gain)
        private int _bitmapGeneration;             // staleness guard for async completions

        // Deep-zoom detail tile: the visible range re-read at screen resolution, drawn over
        // the stretched overview at its own time span (fractions of the duration, so it
        // stays put through a zoom). Same rebuild-key scheme as the overview, minus the
        // column count — a tile is already at screen resolution. The bitmap carries the
        // span it was built for, so a stale tile keeps drawing in the right place until
        // its replacement lands.
        private WaveformData _detail;
        private double _detailStart, _detailEnd;
        private ImageSource _detailBitmap;
        private double _detailBitmapStart, _detailBitmapEnd;
        private WaveformData _requestedDetail;
        private int _requestedDetailLanePx = -1;
        private double _requestedDetailGain = double.NaN;
        private int _detailGeneration;

        private double _gain = 1.0;
        private bool _showClipping;

        public event Action<double> SeekRequested;

        public Brush WaveBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0x4F, 0xC3, 0xF7));
        public Brush PlayheadBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0xFF, 0x52, 0x52));
        public Brush BackgroundBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E));

        // Subtle 1px divider drawn between adjacent channel lanes so multichannel stacks
        // read as distinct lanes rather than one blurred band; a shade lighter than the
        // background but well below the wave color so it doesn't compete for attention.
        public Brush LaneSeparatorBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0x40, 0x40, 0x40));
        private Pen _separatorPen;
        private Pen _playheadPen;

        public WaveformView()
        {
            WaveBrush.Freeze();
            PlayheadBrush.Freeze();
            LaneSeparatorBrush.Freeze();
            RebuildPens();

            // The wave bitmap is 1px per column. Zoomed out, it is rasterized at the screen's
            // own width (peak-downsampled), so it is never squeezed; zoomed in past the data,
            // it is stretched, and NearestNeighbor keeps the crisp per-column look instead
            // of an interpolation blur.
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }

        /// <summary>Re-color the waveform for the current light/dark theme, then redraw.</summary>
        public void SetTheme(Color wave, Color playhead, Color background, Color? clip = null)
        {
            WaveBrush = FrozenBrush(wave);
            PlayheadBrush = FrozenBrush(playhead);
            BackgroundBrush = FrozenBrush(background);
            if (clip.HasValue) ClipColor = clip.Value;
            // The pens capture their brush at construction, and the wave bitmap bakes in
            // the wave/background colors, so both must be rebuilt — not just invalidated —
            // or a theme switch after load leaves the playhead and the lanes in the old colors.
            RebuildPens();
            InvalidateWaveBitmap();
        }

        // Built outside OnRender: the playhead invalidates ~30 Hz, so re-allocating and
        // freezing a Pen every tick was pure churn.
        private void RebuildPens()
        {
            _separatorPen = new Pen(LaneSeparatorBrush, 1.0);
            _separatorPen.Freeze();
            _playheadPen = new Pen(PlayheadBrush, 1.5);
            _playheadPen.Freeze();
        }

        private static Brush FrozenBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public WaveformData Waveform
        {
            get => _waveform;
            set
            {
                _waveform = value;
                // Force a rebuild: drop the cached bitmap and both keys, and bump the
                // generation so any in-flight rebuild for the old waveform is discarded.
                _waveBitmap = null;
                _requestedWaveform = null;
                _requestedLanePx = -1;
                _requestedCols = -1;
                _bitmapGeneration++;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }

        /// <summary>
        /// Vertical magnification of the envelope. The colour is baked into the cached
        /// bitmap and so is the height, so a change here must invalidate exactly what
        /// <see cref="SetTheme"/> invalidates.
        /// </summary>
        /// <remarks>
        /// A WPF ScaleTransform around the blit would be free but wrong: the cached bitmap
        /// has already quantised each column to whole pixels, so scaling it just makes
        /// those blocks taller. The sub-pixel detail the user is magnifying to see only
        /// exists in the float envelope, so it has to be re-rasterized from there.
        /// </remarks>
        public double Gain
        {
            get => _gain;
            set
            {
                double g = value;
                if (double.IsNaN(g) || double.IsInfinity(g) || g <= 0) g = 1.0;
                if (g > Audio.WaveformGain.MaxGain) g = Audio.WaveformGain.MaxGain;
                if (g == _gain) return;

                _gain = g;
                InvalidateWaveBitmap();
            }
        }

        /// <summary>Mark columns whose envelope the lane edge cut off.</summary>
        public bool ShowClipping
        {
            get => _showClipping;
            set
            {
                if (value == _showClipping) return;
                _showClipping = value;
                InvalidateWaveBitmap();
            }
        }

        /// <summary>Colour for clipped columns; set alongside the rest of the theme.</summary>
        public Color ClipColor { get; set; } = Color.FromRgb(0xFF, 0xB3, 0x00);

        /// <summary>
        /// Show a deep-zoom tile over [startFraction, endFraction] of the duration. The
        /// tile must already be in the current stereo display mode.
        /// </summary>
        public void SetDetail(WaveformData tile, double startFraction, double endFraction)
        {
            _detail = tile;
            _detailStart = startFraction;
            _detailEnd = endFraction;
            InvalidateVisual();
        }

        /// <summary>Drop the deep-zoom tile, back to the overview alone.</summary>
        public void ClearDetail()
        {
            // The host calls this on every scroll outside deep zoom; don't redraw for nothing.
            if (_detail == null && _detailBitmap == null) return;
            _detail = null;
            _detailBitmap = null;
            _requestedDetail = null;
            _detailGeneration++;
            InvalidateVisual();
        }

        /// <summary>
        /// Drop the cached bitmap and both rebuild keys, and bump the generation so an
        /// in-flight rebuild for the previous key is discarded when it lands.
        /// </summary>
        private void InvalidateWaveBitmap()
        {
            _waveBitmap = null;
            _requestedWaveform = null;
            _requestedLanePx = -1;
            _requestedCols = -1;
            _requestedGain = double.NaN;
            _bitmapGeneration++;
            // The tile bakes in the same colours and gain.
            _detailBitmap = null;
            _requestedDetail = null;
            _detailGeneration++;
            InvalidateVisual();
        }

        public double PlayheadFraction
        {
            get => _playheadFraction;
            set { _playheadFraction = Clamp01(value); InvalidateVisual(); }
        }

        public static double FractionFromX(double x, double width)
        {
            if (width <= 0) return 0;
            return Clamp01(x / width);
        }

        private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>
        /// Columns to rasterize: one per device pixel of the on-screen width, but never
        /// more than the data has (zoomed in past the data, the bitmap is stretched).
        /// </summary>
        internal static int TargetColumns(double actualWidth, double dpiScaleX, int dataColumns)
        {
            int px = Math.Max(1, (int)Math.Ceiling(actualWidth * dpiScaleX));
            return Math.Min(dataColumns, px);
        }

        private static int ToArgb(Brush brush)
        {
            var c = ((SolidColorBrush)brush).Color;
            return (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
        }

        // Reports one LaneHeight per channel as the desired height, so a wrapping
        // vertical ScrollViewer knows when to show a scrollbar (many-channel files)
        // and when not to (mono/stereo files fit without scrolling).
        protected override Size MeasureOverride(Size availableSize)
        {
            int channels = Math.Max(1, _waveform?.ChannelCount ?? 1);
            double width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
            return new Size(width, channels * LaneHeight);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;

            if (_waveform == null || _waveform.Columns == 0 || w <= 0)
            {
                dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, w, h));
                return;
            }

            int channels = _waveform.ChannelCount;
            // Mono/stereo stretch to fill; >=3ch pinned at LaneHeight (DIP).
            double laneHeightDIP = Math.Max(LaneHeight, h / channels);
            var dpi = VisualTreeHelper.GetDpi(this);
            int lanePixelHeight = Math.Max(1, (int)Math.Round(laneHeightDIP * dpi.DpiScaleY));
            int cols = TargetColumns(w, dpi.DpiScaleX, _waveform.Columns);

            // Rebuild off-thread if stale: the bitmap must match the current waveform ref,
            // lanePixelHeight, gain AND column count. Guard on the last-requested key so we
            // don't spawn a duplicate rebuild every OnRender while one is already in flight
            // for this key. A width-only change keeps drawing the old bitmap, stretched,
            // until the new one lands, so zooming never flashes blank.
            if (!ReferenceEquals(_requestedWaveform, _waveform)
                || _requestedLanePx != lanePixelHeight
                || _requestedGain != _gain
                || _requestedCols != cols)
            {
                _requestedWaveform = _waveform;
                _requestedLanePx = lanePixelHeight;
                _requestedGain = _gain;
                _requestedCols = cols;

                int gen = ++_bitmapGeneration;
                var src = _waveform;
                int lph = lanePixelHeight;
                int waveArgb = ToArgb(WaveBrush);
                int bgArgb = ToArgb(BackgroundBrush);
                double gain = _gain;
                int? clipArgb = _showClipping ? ToArgb(FrozenBrush(ClipColor)) : (int?)null;

                Task.Run(() =>
                {
                    var wf = src.Downsample(cols);
                    var px = WaveformRasterizer.RenderPixels(wf, lph, waveArgb, bgArgb, gain, clipArgb);
                    var bmp = WaveformRasterizer.ToBitmap(px, wf.Columns, wf.ChannelCount * lph);
                    bmp.Freeze();
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        if (gen != _bitmapGeneration) return; // a newer rebuild superseded this one
                        _waveBitmap = bmp;
                        InvalidateVisual();
                    }));
                });
            }

            if (_waveBitmap != null)
                // Stretches the Columns x (channels*lanePixelHeight) bitmap to fill the control.
                dc.DrawImage(_waveBitmap, new Rect(0, 0, w, h));
            else
                dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, w, h));

            RenderDetail(dc, w, h, lanePixelHeight);

            // Lane separators drawn as crisp vectors on top (kept OUT of the bitmap so they
            // stay 1px regardless of the horizontal stretch), between adjacent lanes only.
            if (channels > 1)
            {
                for (int ch = 1; ch < channels; ch++)
                {
                    double y = ch * laneHeightDIP;
                    dc.DrawLine(_separatorPen, new Point(0, y), new Point(w, y));
                }
            }

            double px2 = _playheadFraction * w;
            dc.DrawLine(_playheadPen, new Point(px2, 0), new Point(px2, h));
        }

        private void RenderDetail(DrawingContext dc, double w, double h, int lanePixelHeight)
        {
            var tile = _detail;
            if (tile != null && tile.Columns > 0 && tile.ChannelCount == _waveform.ChannelCount
                && (!ReferenceEquals(_requestedDetail, tile)
                    || _requestedDetailLanePx != lanePixelHeight
                    || _requestedDetailGain != _gain))
            {
                _requestedDetail = tile;
                _requestedDetailLanePx = lanePixelHeight;
                _requestedDetailGain = _gain;

                int gen = ++_detailGeneration;
                double start = _detailStart, end = _detailEnd;
                int lph = lanePixelHeight;
                int waveArgb = ToArgb(WaveBrush);
                int bgArgb = ToArgb(BackgroundBrush);
                double gain = _gain;
                int? clipArgb = _showClipping ? ToArgb(FrozenBrush(ClipColor)) : (int?)null;

                Task.Run(() =>
                {
                    var px = WaveformRasterizer.RenderPixels(tile, lph, waveArgb, bgArgb, gain, clipArgb);
                    var bmp = WaveformRasterizer.ToBitmap(px, tile.Columns, tile.ChannelCount * lph);
                    bmp.Freeze();
                    Dispatcher.BeginInvoke((Action)(() =>
                    {
                        if (gen != _detailGeneration) return;
                        _detailBitmap = bmp;
                        _detailBitmapStart = start;
                        _detailBitmapEnd = end;
                        InvalidateVisual();
                    }));
                });
            }

            if (_detailBitmap == null) return;
            double x0 = _detailBitmapStart * w, x1 = _detailBitmapEnd * w;
            if (x1 > x0) dc.DrawImage(_detailBitmap, new Rect(x0, 0, x1 - x0, h));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            _dragging = true;
            CaptureMouse();
            RaiseSeek(e.GetPosition(this).X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) RaiseSeek(e.GetPosition(this).X);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            _dragging = false;
            ReleaseMouseCapture();
        }

        /// <summary>
        /// True while the pointer is captured for a click-drag scrub. The host reads this
        /// to suppress auto-scrolling: re-centring the timeline under a captured pointer
        /// moves the waveform out from under it on every drag step.
        /// </summary>
        public bool IsDragging => _dragging;

        private void RaiseSeek(double x) => SeekRequested?.Invoke(FractionFromX(x, ActualWidth));
    }
}
