using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace GhBooster
{
    /// <summary>
    /// P3：`.ghdl`（断点续传元数据）读写接缝。
    /// 默认实现用原子写（唯一临时名 + 加锁），与 DownloadEngine 原实现等价；
    /// 测试可注入内存实现，或直接测文件实现。
    /// </summary>
    public interface ISidecarStore
    {
        Sidecar Load(string ghdlPath);
        void Save(string ghdlPath, Sidecar sc);
    }

    public sealed class FileSidecarStore : ISidecarStore
    {
        public static readonly FileSidecarStore Instance = new FileSidecarStore();

        // 与原来 DownloadEngine.SidecarLock 语义一致：全局一把锁，避免多 worker 并发写坏
        static readonly object Lock = new object();

        public Sidecar Load(string ghdlPath)
        {
            try
            {
                if (string.IsNullOrEmpty(ghdlPath) || !File.Exists(ghdlPath)) return null;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                return ser.Deserialize<Sidecar>(File.ReadAllText(ghdlPath, Encoding.UTF8));
            }
            catch { return null; }
        }

        public void Save(string ghdlPath, Sidecar sc)
        {
            if (string.IsNullOrEmpty(ghdlPath) || sc == null) return;
            lock (Lock)
            {
                try
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string tmp = ghdlPath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                    File.WriteAllText(tmp, ser.Serialize(sc), new UTF8Encoding(false));
                    if (File.Exists(ghdlPath)) File.Delete(ghdlPath);
                    File.Move(tmp, ghdlPath);
                }
                catch { }
            }
        }
    }

    /// <summary>sidecar 入口：默认文件实现，测试可替换。</summary>
    public static class SidecarStore
    {
        static ISidecarStore _current = FileSidecarStore.Instance;

        public static ISidecarStore Current
        {
            get { return _current; }
            set { _current = value ?? FileSidecarStore.Instance; }
        }

        public static Sidecar Load(string path) { return _current.Load(path); }
        public static void Save(string path, Sidecar sc) { _current.Save(path, sc); }
        public static void ResetToDefault() { _current = FileSidecarStore.Instance; }
    }
}
