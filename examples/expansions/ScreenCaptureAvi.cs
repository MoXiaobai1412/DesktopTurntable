using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DesktopTurntable
{
    /// <summary>
    /// Minimal, dependency-free Motion-JPEG AVI writer. Each frame is an independently encoded
    /// JPEG, stored as an '00dc' chunk inside a single 'movi' list and indexed by 'idx1'.
    /// It writes to a temporary file and only exposes the final .avi after a valid trailer.
    /// </summary>
    internal sealed class MjpegAviWriter : IDisposable
    {
        private struct IndexEntry
        {
            public uint Offset;
            public uint Size;
        }

        private readonly string _finalPath;
        private readonly string _tempPath;
        private readonly int _width;
        private readonly int _height;
        private readonly int _fps;
        private readonly List<IndexEntry> _entries = new List<IndexEntry>();
        private FileStream _stream;
        private long _riffSizePos;
        private long _moviSizePos;
        private long _moviFourccPos;
        private long _avihPos;
        private long _strhPos;
        private long _avihMaxBytesPos;
        private long _avihTotalFramesPos;
        private long _avihSuggestedPos;
        private long _strhLengthPos;
        private long _strhSuggestedPos;
        private uint _maxFrameSize;
        private bool _finished;
        private bool _aborted;

        public MjpegAviWriter(string path, int width, int height, int fps)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("AVI 输出路径为空。");
            if (width <= 0 || height <= 0) throw new ArgumentException("AVI 画面尺寸无效。");
            if (width > 32000 || height > 32000) throw new ArgumentException("AVI 画面尺寸过大。");
            if (fps <= 0 || fps > 120) throw new ArgumentException("AVI 帧率无效。");
            _finalPath = path;
            _width = width;
            _height = height;
            _fps = fps;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            _tempPath = path + ".writing.tmp";
            if (File.Exists(_tempPath)) File.Delete(_tempPath);
            _stream = new FileStream(_tempPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 262144, FileOptions.SequentialScan);
            WriteHeaders();
        }

        public int FrameCount { get { return _entries.Count; } }
        public int Width { get { return _width; } }
        public int Height { get { return _height; } }
        public int Fps { get { return _fps; } }

        private void PutFourCC(string fourcc)
        {
            byte[] b = Encoding.ASCII.GetBytes(fourcc);
            if (b.Length != 4) throw new ArgumentException("FourCC 必须为 4 个字符。");
            _stream.Write(b, 0, 4);
        }

        private void PutU16(ushort v)
        {
            _stream.WriteByte((byte)(v & 0xFF));
            _stream.WriteByte((byte)((v >> 8) & 0xFF));
        }

        private void PutU32(uint v)
        {
            _stream.WriteByte((byte)(v & 0xFF));
            _stream.WriteByte((byte)((v >> 8) & 0xFF));
            _stream.WriteByte((byte)((v >> 16) & 0xFF));
            _stream.WriteByte((byte)((v >> 24) & 0xFF));
        }

        private void PutI32(int v) { PutU32(unchecked((uint)v)); }

        private void PatchU32(long position, uint value)
        {
            long old = _stream.Position;
            _stream.Position = position;
            PutU32(value);
            _stream.Position = old;
        }

        private void WriteHeaders()
        {
            PutFourCC("RIFF");
            _riffSizePos = _stream.Position;
            PutU32(0);
            PutFourCC("AVI ");

            PutFourCC("LIST");
            PutU32(192); // 'hdrl' + avih chunk (64) + strl LIST (8 + 116)
            PutFourCC("hdrl");

            PutFourCC("avih");
            PutU32(56);
            _avihPos = _stream.Position;
            PutU32((uint)(1000000 / _fps)); // dwMicroSecPerFrame
            _avihMaxBytesPos = _stream.Position;
            PutU32(0);                       // dwMaxBytesPerSec, patched in Finish
            PutU32(0);                       // dwPaddingGranularity
            PutU32(0x10);                    // AVIF_HASINDEX
            _avihTotalFramesPos = _stream.Position;
            PutU32(0);                       // dwTotalFrames, patched
            PutU32(0);                       // dwInitialFrames
            PutU32(1);                       // dwStreams
            _avihSuggestedPos = _stream.Position;
            PutU32(0);                       // dwSuggestedBufferSize, patched
            PutU32((uint)_width);
            PutU32((uint)_height);
            PutU32(0); PutU32(0); PutU32(0); PutU32(0); // dwReserved[4]

            PutFourCC("LIST");
            PutU32(4 + 64 + 48); // 'strl' + strh chunk + strf chunk
            PutFourCC("strl");

            PutFourCC("strh");
            PutU32(56);
            _strhPos = _stream.Position;
            PutFourCC("vids");
            PutFourCC("MJPG");
            PutU32(0);                       // dwFlags
            PutU16(0);                       // wPriority
            PutU16(0);                       // wLanguage
            PutU32(0);                       // dwInitialFrames
            PutU32(1);                       // dwScale
            PutU32((uint)_fps);              // dwRate
            PutU32(0);                       // dwStart
            _strhLengthPos = _stream.Position;
            PutU32(0);                       // dwLength (frames), patched
            _strhSuggestedPos = _stream.Position;
            PutU32(0);                       // dwSuggestedBufferSize, patched
            PutI32(-1);                      // dwQuality
            PutU32(0);                       // dwSampleSize
            PutU16(0); PutU16(0);            // rcFrame.left / top
            PutU16((ushort)_width); PutU16((ushort)_height);

            PutFourCC("strf");
            PutU32(40);
            PutU32(40);                      // biSize
            PutI32(_width);
            PutI32(_height);
            PutU16(1);                       // biPlanes
            PutU16(24);                      // biBitCount
            PutFourCC("MJPG");               // biCompression
            PutU32((uint)((long)_width * _height * 3)); // biSizeImage
            PutI32(0); PutI32(0);            // pels per meter
            PutU32(0); PutU32(0);            // colors used / important

            PutFourCC("LIST");
            _moviSizePos = _stream.Position;
            PutU32(0);                       // patched in Finish
            _moviFourccPos = _stream.Position;
            PutFourCC("movi");
        }

        /// <summary>Appends one complete JPEG image as a video frame.</summary>
        public void WriteFrame(byte[] jpeg)
        {
            if (_finished || _aborted || _stream == null) throw new ObjectDisposedException("MjpegAviWriter");
            if (jpeg == null || jpeg.Length == 0) throw new ArgumentException("JPEG 帧为空。");
            if ((long)_stream.Position + jpeg.Length + 16 > uint.MaxValue)
                throw new IOException("录制文件超过 AVI 单文件 4GB 上限，请缩短本次录制。");
            long chunkPos = _stream.Position;
            PutFourCC("00dc");
            PutU32((uint)jpeg.Length);
            _stream.Write(jpeg, 0, jpeg.Length);
            if ((jpeg.Length & 1) != 0) _stream.WriteByte(0);
            IndexEntry e;
            e.Offset = (uint)(chunkPos - _moviFourccPos);
            e.Size = (uint)jpeg.Length;
            _entries.Add(e);
            if ((uint)jpeg.Length > _maxFrameSize) _maxFrameSize = (uint)jpeg.Length;
        }

        /// <summary>Writes the idx1 index, patches all RIFF sizes and publishes the .avi atomically.</summary>
        public void Finish()
        {
            if (_finished) return;
            if (_aborted) throw new ObjectDisposedException("MjpegAviWriter");
            if (_stream == null) throw new ObjectDisposedException("MjpegAviWriter");
            if (_entries.Count == 0) throw new InvalidOperationException("没有可写入 AVI 的帧。");
            long idxPos = _stream.Position;
            PutFourCC("idx1");
            PutU32((uint)(_entries.Count * 16));
            for (int i = 0; i < _entries.Count; i++)
            {
                PutFourCC("00dc");
                PutU32(0x10); // AVIIF_KEYFRAME
                PutU32(_entries[i].Offset);
                PutU32(_entries[i].Size);
            }
            _stream.Flush();
            long fileLength = _stream.Length;
            if (fileLength > uint.MaxValue) throw new IOException("AVI 文件超过 4GB 上限。");

            PatchU32(_riffSizePos, (uint)(fileLength - 8));
            PatchU32(_moviSizePos, (uint)(idxPos - (_moviSizePos + 4)));
            PatchU32(_avihMaxBytesPos, (uint)Math.Min(uint.MaxValue, (ulong)Math.Max(1u, _maxFrameSize) * (uint)_fps));
            PatchU32(_avihTotalFramesPos, (uint)_entries.Count);
            PatchU32(_avihSuggestedPos, _maxFrameSize);
            PatchU32(_strhLengthPos, (uint)_entries.Count);
            PatchU32(_strhSuggestedPos, _maxFrameSize);
            _stream.Flush(true);
            _stream.Dispose();
            _stream = null;

            if (File.Exists(_finalPath)) throw new IOException("目标录制文件已经存在：" + _finalPath);
            File.Move(_tempPath, _finalPath);
            _finished = true;
        }

        public void Abort()
        {
            if (_aborted) return;
            _aborted = true;
            _finished = true;
            try { if (_stream != null) { _stream.Dispose(); _stream = null; } } catch (Exception) { }
            try { if (!string.IsNullOrEmpty(_tempPath) && File.Exists(_tempPath)) File.Delete(_tempPath); } catch (Exception) { }
        }

        public void Dispose()
        {
            if (!_finished) Abort();
        }
    }
}
