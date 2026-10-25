using System;
using NAudio.Wave;

namespace QuickLook.Plugin.AudioViewer.Audio
{
    /// <summary>
    /// A frame range of another stream, presented as a stream of its own, so the
    /// whole-stream scanners (<see cref="WaveformData.Compute(WaveStream,int,System.Threading.CancellationToken)"/>,
    /// the STFT) can run over just the part a deep-zoom tile needs. Does not own the
    /// source: disposing the slice leaves it open for the next tile.
    /// </summary>
    internal sealed class WaveStreamSlice : WaveStream
    {
        private readonly WaveStream _source;
        private readonly long _startByte;
        private readonly long _length;
        private long _position;

        public WaveStreamSlice(WaveStream source, long startFrame, long frames)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            int block = Math.Max(1, source.BlockAlign);
            long sourceLength = source.Length;
            _startByte = Math.Min(sourceLength, Math.Max(0, startFrame) * block);
            _length = Math.Max(0, Math.Min(Math.Max(0, frames) * block, sourceLength - _startByte));
            _length -= _length % block;
        }

        public override WaveFormat WaveFormat => _source.WaveFormat;

        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set => _position = Math.Max(0, Math.Min(_length, value));
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long remaining = _length - _position;
            if (remaining <= 0) return 0;
            if (count > remaining) count = (int)remaining;

            // Only seek when someone else moved the shared reader; a seek can be costly
            // on compressed formats.
            long want = _startByte + _position;
            if (_source.Position != want) _source.Position = want;

            int read = _source.Read(buffer, offset, count);
            _position += read;
            return read;
        }

        // Deliberately leaves _source alone: it is the long-lived tile reader.
        protected override void Dispose(bool disposing) { }
    }
}
