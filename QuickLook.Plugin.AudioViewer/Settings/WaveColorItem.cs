using System.Windows.Media;

namespace QuickLook.Plugin.AudioViewer.Settings
{
    /// <summary>One row of the waveform colour list.</summary>
    internal sealed class WaveColorItem
    {
        public WaveColorItem(string name, Brush swatch)
        {
            Name = name;
            Swatch = swatch;
        }

        public string Name { get; }
        public Brush Swatch { get; }
        public override string ToString() => Name; // read out by screen readers
    }
}
