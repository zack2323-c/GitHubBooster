using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GhBooster
{
    /// <summary>
    /// 日志输出接缝（P0）：默认写文件；测试可替换为内存实现，
    /// 既能断言「这条错误被记下来了」，又不产生磁盘文件。
    /// </summary>
    public interface ILogSink
    {
        void Write(string line);
    }

    /// <summary>默认实现：追加到 data\log.txt，超过 2MB 滚动。</summary>
    internal sealed class FileLogSink : ILogSink
    {
        public void Write(string line)
        {
            try
            {
                string file = Util.LogFile;
                FileInfo fi = new FileInfo(file);
                if (fi.Exists && fi.Length > 2 * 1024 * 1024)
                {
                    try { File.Delete(file); } catch { }
                }
                File.AppendAllText(file, line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    /// <summary>测试用实现：只记在内存里。</summary>
    public sealed class MemoryLogSink : ILogSink
    {
        readonly List<string> _lines = new List<string>();
        public void Write(string line)
        {
            lock (_lines) _lines.Add(line);
        }
        public string[] Snapshot()
        {
            lock (_lines) return _lines.ToArray();
        }
        public void Clear()
        {
            lock (_lines) _lines.Clear();
        }
    }
}
