using System.Threading;
using NAudio.Wave;

namespace QuickLook.Plugin.AudioViewer.Audio
{
    /// <summary>
    /// Passes a stream through while recording how much of it has been read, so the loading
    /// animation (UI thread) can follow a scan (worker thread). Owns its source.
    /// </summary>
    internal sealed class ProgressStream : WaveStream
    {
        private readonly WaveStream _source;
        private readonly long _length;
        private long _read;

        public ProgressStream(WaveStream source)
        {
            _source = source;
            _length = source.Length;
        }

        /// <summary>Share read so far, 0..1. Safe from any thread; never touches the source.</summary>
        public double Fraction =>
            _length <= 0 ? 0 : System.Math.Min(1.0, Interlocked.Read(ref _read) / (double)_length);

        public override WaveFormat WaveFormat => _source.WaveFormat;
        public override int BlockAlign => _source.BlockAlign;
        public override long Length => _source.Length;
        public override long Position { get => _source.Position; set => _source.Position = value; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = _source.Read(buffer, offset, count);
            Interlocked.Add(ref _read, n);
            return n;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _source.Dispose();
            base.Dispose(disposing);
        }
    }
}
