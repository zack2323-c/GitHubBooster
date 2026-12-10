using System;
using System.IO;

namespace GhBooster
{
    /// <summary>
    /// P3：分块写入服务——按偏移把网络缓冲写进 .part 文件。
    /// 从 DownloadEngine 的下载循环里抽出，便于单测（偏移是否正确、越界行为）。
    /// </summary>
    public interface IChunkWriter
    {
        /// <summary>把 buffer[0..count) 写到 fs 的 offset 位置；返回实际写入字节数。</summary>
        int WriteAt(FileStream fs, long offset, byte[] buffer, int count);
    }

    public sealed class FileChunkWriter : IChunkWriter
    {
        public static readonly FileChunkWriter Instance = new FileChunkWriter();

        public int WriteAt(FileStream fs, long offset, byte[] buffer, int count)
        {
            if (fs == null) throw new ArgumentNullException("fs");
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (count <= 0) return 0;
            if (offset < 0) throw new ArgumentOutOfRangeException("offset");
            fs.Seek(offset, SeekOrigin.Begin);
            fs.Write(buffer, 0, count);
            return count;
        }
    }

    /// <summary>分块写入入口：默认文件实现，测试可替换。</summary>
    public static class ChunkWriterService
    {
        static IChunkWriter _current = FileChunkWriter.Instance;

        public static IChunkWriter Current
        {
            get { return _current; }
            set { _current = value ?? FileChunkWriter.Instance; }
        }

        public static int WriteAt(FileStream fs, long offset, byte[] buffer, int count)
        {
            return _current.WriteAt(fs, offset, buffer, count);
        }

        public static void ResetToDefault() { _current = FileChunkWriter.Instance; }
    }
}
