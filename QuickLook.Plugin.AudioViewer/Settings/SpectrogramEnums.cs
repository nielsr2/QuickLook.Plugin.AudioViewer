namespace QuickLook.Plugin.AudioViewer.Settings
{
    /// <summary>How the waveform and spectrogram views are arranged.</summary>
    public enum LayoutMode
    {
        /// <summary>Waveform on top (1/4 height), spectrogram below (3/4+), both visible.</summary>
        Stacked,
        /// <summary>One view at a time; a button toggles waveform ⇄ spectrogram.</summary>
        Single
    }

    /// <summary>Spectrogram vertical (frequency) axis warping.</summary>
    public enum FrequencyScale
    {
        Linear,
        Log,
        Mel
    }

    /// <summary>How magnitude maps to color intensity.</summary>
    /// <remarks>
    /// Members are appended, never reordered: the settings combo casts its SelectedIndex
    /// straight to this enum, so the XAML item order must stay in lockstep.
    /// </remarks>
    public enum AmplitudeScale
    {
        /// <summary>Logarithmic (dB) — reveals quiet detail. 20*log10(magnitude).</summary>
        Decibel,
        /// <summary>Linear magnitude — emphasizes loud peaks.</summary>
        Linear,
        /// <summary>
        /// Half-gain logarithmic, 10*log10(magnitude), against the same contrast floor.
        /// Halving the log gain while keeping the floor lifts quiet material well up the
        /// colour ramp — a bin at 1e-4 reads -40 instead of -80 — so background detail and
        /// upper partials stay visible where the plain dB scale crushes them toward black.
        ///
        /// Named for Sonic Visualiser's dBV^2, which is what this option was requested as.
        /// Note that the literal reading of that name (log of the squared magnitude,
        /// 10*log10(m^2)) is identical to <see cref="Decibel"/> and would render exactly
        /// the same image, so it cannot be what distinguishes the two in practice.
        /// </summary>
        DecibelSquared
    }

    /// <summary>Spectrogram color palette.</summary>
    public enum SpectrogramColormap
    {
        Magma,
        Viridis,
        Grayscale,
        Inferno,
        Plasma,
        Turbo,
        Heat
    }

    /// <summary>How the file-info overlay is presented.</summary>
    public enum FileInfoDisplay
    {
        /// <summary>Unobtrusive info pill in the bottom-right; hovering it reveals the box, which auto-hides.</summary>
        HoverIcon,
        /// <summary>Full info box: draggable anywhere in the pane, with a ✕ to dismiss, remembers its position.</summary>
        DraggableBox
    }

    /// <summary>How a stereo (2-channel) file's waveform is presented.</summary>
    /// <remarks>
    /// Members are appended, never reordered: the settings combo casts its SelectedIndex
    /// straight to this enum, so the XAML item order must stay in lockstep. Applies to
    /// stereo only; mono and 3+‑channel files ignore it and always render per-channel lanes.
    /// </remarks>
    public enum StereoWaveformMode
    {
        /// <summary>Two stacked lanes, one per channel (L over R).</summary>
        Split,
        /// <summary>One lane from the sample-exact (L+R)/2 mono mix — the classic pre-split look (default).</summary>
        MonoAverage,
        /// <summary>One lane; per column, min of both mins and max of both maxes. Never hides a peak.</summary>
        PeakUnion
    }

    /// <summary>What the middle term of the spectrogram hover readout shows.</summary>
    /// <remarks>
    /// Members are appended, never reordered: the settings combo casts its SelectedIndex
    /// straight to this enum, so the XAML item order must stay in lockstep.
    /// </remarks>
    public enum HoverReadoutMode
    {
        /// <summary>Nearest 12-TET note plus cents deviation, e.g. "E7 -14¢".</summary>
        MidiNote,
        /// <summary>Raw cursor frequency, e.g. "2.5 kHz".</summary>
        Frequency,
        /// <summary>Both terms, e.g. "A4 +2¢  ·  440 Hz" (default).</summary>
        Both
    }

    /// <summary>How the spectrogram hover readout is laid out.</summary>
    /// <remarks>
    /// Members are appended, never reordered: the settings combo casts its SelectedIndex
    /// straight to this enum, so the XAML item order must stay in lockstep.
    /// </remarks>
    public enum HoverReadoutStyle
    {
        /// <summary>Labelled rows — "Time", "Note", "Level" — one per line (default).</summary>
        Box,
        /// <summary>The values alone on a single line, separated by "·".</summary>
        Compact
    }

    /// <summary>How densely the time axis is marked.</summary>
    /// <remarks>
    /// Members are appended, never reordered: the settings combo casts its SelectedIndex
    /// straight to this enum, so the XAML item order must stay in lockstep.
    /// </remarks>
    public enum TimeAxisDensity
    {
        /// <summary>Fewer, further-apart marks.</summary>
        Sparse,
        /// <summary>The long-standing spacing (default).</summary>
        Normal,
        /// <summary>More marks, as many as fit without overlapping.</summary>
        Dense
    }

    /// <summary>Which light/dark palette the viewer uses.</summary>
    /// <remarks>
    /// Members are appended, never reordered: the settings combo casts its SelectedIndex
    /// straight to this enum, so the XAML item order must stay in lockstep.
    /// </remarks>
    public enum ThemeMode
    {
        /// <summary>Take QuickLook's theme, falling back to the OS app theme (default).</summary>
        FollowHost,
        /// <summary>Always the light palette, whatever the host reports.</summary>
        Light,
        /// <summary>Always the dark palette, whatever the host reports.</summary>
        Dark
    }

    /// <summary>When the spectrogram colormap is inverted.</summary>
    /// <remarks>
    /// Replaces the pre-1.6 ReverseColormap bool. A separate "auto-invert in light mode"
    /// switch alongside that bool would have created a double negative — ticking both in
    /// light mode gives back the un-inverted map — with no way to tell a deliberate
    /// "false" from the default one. Folding both into a single three-way choice removes
    /// the ambiguity entirely.
    ///
    /// Members are appended, never reordered: the settings combo casts its SelectedIndex
    /// straight to this enum, so the XAML item order must stay in lockstep.
    /// </remarks>
    public enum ReverseColormapMode
    {
        /// <summary>Never invert (default).</summary>
        Never,
        /// <summary>Always invert, in either theme.</summary>
        Always,
        /// <summary>Invert only in light mode, so light-based maps suit a light background.</summary>
        AutoLight
    }

    /// <summary>What plays over a pane while it is being computed.</summary>
    /// <remarks>
    /// Appended, never reordered (the combo casts SelectedIndex). Everything after Random is
    /// an animation Random may pick.
    /// </remarks>
    public enum LoadingAnimation
    {
        /// <summary>Plain status text only.</summary>
        Off,
        /// <summary>A different one each time.</summary>
        Random,
        /// <summary>A light beam leaves the waveform behind it.</summary>
        Scanner,
        Pulse,
        Shimmer,
        Stardust,
        Lissajous,
        TapeReels,
        Seismograph,
        FallingBlocks,
        CatOnTheLine,
        MicCheck,

        // From here on: animations that turn into the finished spectrogram, in its colours
        // (LoadingArt.HasTransition compares against Stretch).
        Stretch,
        /// <summary>A line splits into bands that widen into the spectrogram.</summary>
        Prism,
        FocusPull,
        Ridgelines,
        Embers,

        // From here on: quiet ones, on the theme's background (LoadingArt.IsQuiet compares
        // against Horizon).
        /// <summary>A thin line grows across, then fades into the spectrogram (default).</summary>
        Horizon,
        SoftFocus,
        LowHills,
        SettlingDust
    }

    /// <summary>How the time axis zooms.</summary>
    /// <remarks>
    /// Members are appended, never reordered: the settings combo casts its SelectedIndex
    /// straight to this enum, so the XAML item order must stay in lockstep.
    /// </remarks>
    public enum TimeZoomMode
    {
        /// <summary>The pre-zoom behaviour: a fixed ~80 px/s timeline that only pans.</summary>
        Fixed,
        /// <summary>Fit ↔ the detail computed on load; layout only, nothing re-rendered.</summary>
        Overview,
        /// <summary>Overview, plus zoom past it: the visible range is re-rendered (default).</summary>
        Deep
    }

    /// <summary>How far deep zoom may go.</summary>
    /// <remarks>Appended, never reordered (the combo casts SelectedIndex).</remarks>
    public enum DeepZoomLimit
    {
        /// <summary>1 ms per pixel (1000 px/s).</summary>
        Millisecond,
        /// <summary>0.1 ms per pixel (10,000 px/s).</summary>
        TenthMillisecond,
        /// <summary>Individual samples, each several pixels wide (default).</summary>
        Samples
    }

    /// <summary>STFT overlap for the deep-zoom spectrogram tile, which sets its smallest hop.</summary>
    /// <remarks>Appended, never reordered (the combo casts SelectedIndex).</remarks>
    public enum DeepZoomOverlap
    {
        /// <summary>75 %: hop = fftSize / 4, the same floor as the overview.</summary>
        Percent75,
        /// <summary>87.5 %: hop = fftSize / 8 (default).</summary>
        Percent87,
        /// <summary>93.75 %: hop = fftSize / 16.</summary>
        Percent94
    }
}
