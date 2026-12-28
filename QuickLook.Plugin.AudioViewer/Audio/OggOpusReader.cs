using System;
using System.Collections.Generic;
using System.IO;
using Concentus.Structs;
using NAudio.Wave;

namespace QuickLook.Plugin.AudioViewer.Audio
{
    /// <summary>
    /// A seekable reader for Opus audio in an Ogg container (RFC 7845), decoded with the
    /// managed Concentus decoder to 32-bit float. Opus always decodes at 48 kHz, whatever
    /// rate the source had. Mono, stereo and multichannel (mapping families 0, 1, 2 and 255)
    /// are supported; surround channels are delivered in WAV order.
    /// <para>
    /// Seeks are sample-accurate, which the deep-zoom tiles rely on: decoding restarts at a
    /// page at least half a second early so the decoder state has converged by the target sample.
    /// Only the first Opus stream of a chained file is read.
    /// </para>
    /// </summary>
    public sealed class OggOpusReader : WaveStream
    {
        private const int Rate = 48000;
        private const int MaxPacketSamples = 5760;       // 120 ms, the longest Opus packet
        // Decoded and thrown away before a seek target. RFC 7845 asks for at least 80 ms, but
        // sustained tones were still up to 0.06 off then; at 500 ms the error is inaudible.
        private const int PreRoll = Rate / 2;
        private const int DecodeThrough = Rate / 2;      // shorter forward jumps just decode on
        private const long MaxSamples = 30L * 24 * 3600 * Rate; // a longer file means a corrupt granule

        // Vorbis channel order (mapping family 1) to WAV order, indexed by channel count.
        private static readonly int[][] WavOrder =
        {
            null, null, null,
            new[] { 0, 2, 1 },                 // L R C
            null,                              // L R BL BR: already in order
            new[] { 0, 2, 1, 3, 4 },           // L R C BL BR
            new[] { 0, 2, 1, 5, 3, 4 },        // L R C LFE BL BR
            new[] { 0, 2, 1, 6, 5, 3, 4 },     // L R C LFE BC SL SR
            new[] { 0, 2, 1, 7, 5, 6, 3, 4 }   // L R C LFE BL BR SL SR
        };

        private struct Page
        {
            public long Offset;
            public long Granule;     // -1 when no packet ends on the page
            public uint Serial;
            public bool Continued;   // the first packet started on an earlier page
            public bool First;       // beginning of a logical stream
            public byte[] Lacing;
            public long BodyOffset;
            public int BodyLength;
            public long End => BodyOffset + BodyLength;
        }

        private readonly object _lock = new object();
        private readonly FileStream _fs;
        private readonly WaveFormat _format;
        private readonly OpusMSDecoder _decoder;
        private readonly int _channels;
        private readonly float _gain;
        private readonly uint _serial;
        private readonly long _audioOffset;    // file offset of the first audio page
        private readonly long _firstGranule;   // granule position where the audio starts
        private readonly int _preSkip;
        private readonly long _length;

        // Seek index: pages on which a packet ends, by ascending granule position.
        private readonly List<long> _pageGranules = new List<long>();
        private readonly List<long> _pageOffsets = new List<long>();

        // Decoder state. Sample positions in here are granule positions.
        private long _nextPageOffset;
        private byte[] _partial;               // packet continuing onto the next page
        private readonly Queue<byte[]> _packets = new Queue<byte[]>();
        private long _nextSample;              // where the next queued packet starts
        private readonly float[] _frame;
        private long _frameStart;
        private int _frameSamples;

        private long _position; // bytes

        public OggOpusReader(string path)
        {
            _fs = File.OpenRead(path);
            try
            {
                if (!FindOpusStream(_fs, out var page, out var head))
                    throw new FormatException("Not an Ogg Opus file.");
                _serial = page.Serial;

                _channels = head[9];
                _preSkip = head[10] | head[11] << 8;
                InputSampleRate = head[12] | head[13] << 8 | head[14] << 16 | head[15] << 24;
                _gain = (float)Math.Pow(10, (short)(head[16] | head[17] << 8) / (20.0 * 256));
                _decoder = CreateDecoder(head, _channels);
                _frame = new float[MaxPacketSamples * _channels];
                _format = WaveFormat.CreateIeeeFloatWaveFormat(Rate, _channels);

                _audioOffset = SkipTags(page.End);
                long lastGranule = BuildIndex();

                // The first page's granule says where it ends; a stream cut out of a longer
                // one does not start at 0.
                RestartAt(_audioOffset, 0);
                while (_packets.Count == 0 && LoadPage(dropPackets: false)) { }
                _firstGranule = _nextSample;
                RestartAt(_audioOffset, _firstGranule);

                long samples = lastGranule - _firstGranule - _preSkip;
                if (samples > MaxSamples)
                    throw new FormatException("Implausible Opus stream length.");
                _length = Math.Max(0, samples) * _format.BlockAlign;
            }
            catch
            {
                _fs.Dispose();
                throw;
            }
        }

        /// <summary>Sample rate of the material before encoding, or 0 if unknown. Informational.</summary>
        public int InputSampleRate { get; }

        public override WaveFormat WaveFormat => _format;

        public override long Length => _length;

        public override long Position
        {
            get { lock (_lock) return _position; }
            set
            {
                // Cheap: the decoder only moves on the next Read.
                lock (_lock)
                {
                    value = Math.Max(0, Math.Min(_length, value));
                    _position = value - value % _format.BlockAlign;
                }
            }
        }

        /// <summary>True if the file is an Ogg container holding an Opus stream, whatever its extension.</summary>
        public static bool IsOpus(string path)
        {
            using (var fs = File.OpenRead(path))
                return FindOpusStream(fs, out _, out _);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            lock (_lock)
            {
                int block = _format.BlockAlign;
                int wanted = (int)Math.Min(count, _length - _position) / block;
                int done = 0;
                while (done < wanted)
                {
                    long target = _firstGranule + _preSkip + _position / block;
                    bool frameReady = SeekFrame(target);

                    int n = wanted - done;
                    if (frameReady && target >= _frameStart)
                    {
                        int skip = (int)(target - _frameStart);
                        n = Math.Min(n, _frameSamples - skip);
                        Buffer.BlockCopy(_frame, skip * block, buffer, offset + done * block, n * block);
                    }
                    else
                    {
                        // Lost pages: keep the timeline by playing the hole as silence.
                        if (frameReady) n = (int)Math.Min(n, _frameStart - target);
                        Array.Clear(buffer, offset + done * block, n * block);
                    }
                    done += n;
                    _position += (long)n * block;
                }
                return done * block;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) lock (_lock) _fs.Dispose();
            base.Dispose(disposing);
        }

        // ---- Decoding ----

        /// <summary>
        /// Decode until the current frame ends after <paramref name="target"/>. The frame
        /// starts after it only when the stream has a hole there. False at the end.
        /// </summary>
        private bool SeekFrame(long target)
        {
            long frameEnd = _frameStart + _frameSamples;
            if (target < _frameStart || target > frameEnd + DecodeThrough)
            {
                // In a hole just before the current frame there is nothing to go back for.
                if (!(target < _frameStart && target >= _holeStart)) Restart(target);
            }
            while (target >= _frameStart + _frameSamples)
                if (!DecodeNext()) return false;
            return true;
        }

        private long _holeStart; // end of the audio before the current frame

        private void Restart(long target)
        {
            int i = _pageGranules.BinarySearch(target - PreRoll);
            if (i < 0) i = ~i - 1; // last page ending at or before the wanted start
            if (i < 0)
            {
                RestartAt(_audioOffset, _firstGranule);
                return;
            }
            // The page's own packets end where decoding should start, but the packet it may
            // leave unfinished is the first one needed.
            RestartAt(_pageOffsets[i], _pageGranules[i]);
            LoadPage(dropPackets: true);
        }

        private void RestartAt(long pageOffset, long sample)
        {
            _decoder.ResetState();
            _packets.Clear();
            _partial = null;
            _nextPageOffset = pageOffset;
            _nextSample = _frameStart = _holeStart = sample;
            _frameSamples = 0;
        }

        private bool DecodeNext()
        {
            while (_packets.Count == 0)
                if (!LoadPage(dropPackets: false)) return false;

            var packet = _packets.Dequeue();
            int samples = PacketSamples(packet);
            int decoded = 0;
            try
            {
                decoded = _decoder.DecodeMultistream(packet, _frame, MaxPacketSamples, false);
            }
            catch (Exception)
            {
                // A corrupt packet costs its own duration in silence, not the whole preview.
            }

            decoded = Math.Max(0, Math.Min(decoded, samples));
            int values = decoded * _channels;
            if (_gain != 1f)
                for (int i = 0; i < values; i++) _frame[i] *= _gain;
            Array.Clear(_frame, values, samples * _channels - values);

            _holeStart = _frameStart + _frameSamples;
            _frameStart = _nextSample;
            _frameSamples = samples;
            _nextSample += samples;
            return true;
        }

        /// <summary>Queue the packets of the next page of our stream. False at the end of the file.</summary>
        private bool LoadPage(bool dropPackets)
        {
            Page page;
            do
            {
                if (!ReadPage(_fs, _nextPageOffset, out page)) return false;
                _nextPageOffset = page.End;
            } while (page.Serial != _serial);

            var body = ReadBody(_fs, page);
            bool skipFirst = page.Continued && _partial == null; // its start was lost or never read
            if (!page.Continued) _partial = null;

            long pageSamples = 0;
            int start = 0, end = 0;
            foreach (byte lace in page.Lacing)
            {
                end += lace;
                if (lace == 255) continue; // packet goes on

                var packet = Join(_partial, body, start, end - start);
                _partial = null;
                start = end;
                if (skipFirst) { skipFirst = false; continue; }

                int samples = PacketSamples(packet);
                if (dropPackets || samples == 0) continue;
                _packets.Enqueue(packet);
                pageSamples += samples;
            }
            if (end > start && !skipFirst) _partial = Join(_partial, body, start, end - start);

            // The granule position is where the page's last packet ends. Later than counted
            // means pages were lost; earlier is just end trimming, which Length covers.
            if (!dropPackets && _packets.Count > 0 && page.Granule >= 0)
                _nextSample = Math.Max(_nextSample, page.Granule - pageSamples);
            return true;
        }

        private static byte[] Join(byte[] head, byte[] body, int start, int count)
        {
            int headLength = head?.Length ?? 0;
            var packet = new byte[headLength + count];
            if (headLength > 0) Buffer.BlockCopy(head, 0, packet, 0, headLength);
            Buffer.BlockCopy(body, start, packet, headLength, count);
            return packet;
        }

        /// <summary>Duration of a packet at 48 kHz from its TOC byte (RFC 6716 section 3.1); 0 if invalid.</summary>
        internal static int PacketSamples(byte[] packet)
        {
            if (packet.Length == 0) return 0;
            int config = packet[0] >> 3;
            int frame = config >= 16 ? 120 << (config & 3)      // CELT: 2.5, 5, 10, 20 ms
                : config >= 12 ? 480 << (config & 1)            // hybrid: 10, 20 ms
                : (config & 3) == 3 ? 2880 : 480 << (config & 3); // SILK: 10, 20, 40, 60 ms

            int code = packet[0] & 3;
            int frames = code == 0 ? 1 : code < 3 ? 2 : packet.Length > 1 ? packet[1] & 0x3F : 0;
            int samples = frame * frames;
            return samples <= MaxPacketSamples ? samples : 0;
        }

        // ---- Headers and index ----

        private static OpusMSDecoder CreateDecoder(byte[] head, int channels)
        {
            int family = head[18];
            int streams, coupled;
            var mapping = new byte[channels];
            if (family == 0)
            {
                if (channels < 1 || channels > 2) throw new FormatException("Bad Opus channel count.");
                streams = 1;
                coupled = channels - 1;
                if (channels == 2) mapping[1] = 1;
            }
            else if (family == 1 || family == 2 || family == 255)
            {
                if (channels < 1 || head.Length < 21 + channels) throw new FormatException("Bad Opus header.");
                streams = head[19];
                coupled = head[20];
                var order = family == 1 && channels < WavOrder.Length ? WavOrder[channels] : null;
                for (int c = 0; c < channels; c++)
                    mapping[c] = head[21 + (order?[c] ?? c)];
            }
            else
            {
                throw new NotSupportedException("Unsupported Opus channel mapping " + family + ".");
            }
            // Not OpusCodecFactory, which may load a native opus library off the search path.
#pragma warning disable CS0618
            return new OpusMSDecoder(Rate, channels, streams, coupled, mapping);
#pragma warning restore CS0618
        }

        /// <summary>Find the Opus stream among the stream-start pages at the front of the file.</summary>
        private static bool FindOpusStream(Stream fs, out Page page, out byte[] head)
        {
            long offset = 0;
            while (ReadPage(fs, offset, out page) && page.First)
            {
                head = ReadBody(fs, page);
                // "OpusHead", then a version whose upper four bits must be 0.
                if (head.Length >= 19 && System.Text.Encoding.ASCII.GetString(head, 0, 8) == "OpusHead"
                    && head[8] < 16)
                    return true;
                offset = page.End;
            }
            head = null;
            return false;
        }

        /// <summary>The comment header fills whole pages; audio starts on the page after it.</summary>
        private long SkipTags(long offset)
        {
            while (ReadPage(_fs, offset, out var page))
            {
                offset = page.End;
                if (page.Serial == _serial && Array.Exists(page.Lacing, l => l < 255)) return offset;
            }
            throw new FormatException("Opus file has no audio.");
        }

        /// <summary>Index our stream's pages; returns its last granule position.</summary>
        private long BuildIndex()
        {
            long last = 0, offset = _audioOffset;
            while (ReadPage(_fs, offset, out var page))
            {
                offset = page.End;
                if (page.Serial != _serial || page.Granule < 0) continue;
                if (page.First) break; // a chained stream that reuses our serial
                last = page.Granule;
                if (_pageGranules.Count > 0 && last <= _pageGranules[_pageGranules.Count - 1]) continue;
                _pageGranules.Add(last);
                _pageOffsets.Add(page.Offset);
            }
            return last;
        }

        // ---- Ogg pages ----

        /// <summary>
        /// Read the header of the first complete page at or after <paramref name="offset"/>,
        /// skipping damaged data. False when there is none.
        /// </summary>
        private static bool ReadPage(Stream fs, long offset, out Page page)
        {
            page = default;
            var header = new byte[27];
            while (true)
            {
                fs.Position = offset;
                if (!Fill(fs, header)) return false;
                if (header[0] == 'O' && header[1] == 'g' && header[2] == 'g' && header[3] == 'S' && header[4] == 0)
                {
                    var lacing = new byte[header[26]];
                    if (!Fill(fs, lacing)) return false;
                    int length = 0;
                    foreach (byte l in lacing) length += l;

                    page.Offset = offset;
                    page.Continued = (header[5] & 1) != 0;
                    page.First = (header[5] & 2) != 0;
                    page.Granule = BitConverter.ToInt64(header, 6);
                    page.Serial = BitConverter.ToUInt32(header, 14);
                    page.Lacing = lacing;
                    page.BodyOffset = offset + header.Length + lacing.Length;
                    page.BodyLength = length;
                    if (page.End <= fs.Length) return true;
                    // Cut off, or a false match inside damaged data: look further on.
                }
                offset = FindCapture(fs, offset + 1);
                if (offset < 0) return false;
            }
        }

        private static long FindCapture(Stream fs, long offset)
        {
            fs.Position = offset;
            int matched = 0, b;
            while ((b = fs.ReadByte()) >= 0)
            {
                if (b == "OggS"[matched]) matched++;
                else matched = b == 'O' ? 1 : 0;
                if (matched == 4) return fs.Position - 4;
            }
            return -1;
        }

        private static byte[] ReadBody(Stream fs, Page page)
        {
            var body = new byte[page.BodyLength];
            fs.Position = page.BodyOffset;
            if (!Fill(fs, body)) throw new EndOfStreamException();
            return body;
        }

        private static bool Fill(Stream fs, byte[] buffer)
        {
            int done = 0, r;
            while (done < buffer.Length && (r = fs.Read(buffer, done, buffer.Length - done)) > 0) done += r;
            return done == buffer.Length;
        }
    }
}
