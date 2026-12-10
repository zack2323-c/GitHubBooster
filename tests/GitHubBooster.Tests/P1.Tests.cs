using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GhBooster.Tests
{
    /// <summary>
    /// P1 特征测试（轻量 runner）：先录基线，再断言关键字段。
    /// 编译（项目根 build 目录）：
    ///   csc /out:tests\out\P1.Tests.exe /r:System.Web.Extensions.dll ^
    ///       src\Core\Util.cs src\Core\LogSink.cs src\Core\Settings.cs src\Ip\Resolver.cs ^
    ///       src\Hosts\HostsFile.cs src\Download\DownloadFeedback.cs tests\GitHubBooster.Tests\P1.Tests.cs
    /// </summary>
    static class P1Tests
    {
        static int _fail;

        static void Check(string name, bool ok, string detail = "")
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || detail.Length == 0 ? "" : ("  [" + detail + "]")));
            if (!ok) _fail++;
        }

        static IList<MirrorDef> Mirrors()
        {
            return new List<MirrorDef>
            {
                new MirrorDef("ghfast", "https://ghfast.top", ""),
                new MirrorDef("gh-proxy", "https://gh-proxy.com", "")
            };
        }

        static int Main()
        {
            Environment.SetEnvironmentVariable("GHB_TEST_MODE", "1");
            // 数据目录放临时目录，避免写真实 APPDATA
            string data = Path.Combine(Path.GetTempPath(), "ghb_p1_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(data);
            Environment.SetEnvironmentVariable("GHB_DATA_DIR", data);

            try
            {
                ResolverMatrix();
                HostsFileMatrix();
                FeedbackMatrix();
                SidecarMatrix();
                Console.WriteLine(_fail == 0 ? "ALL PASS" : (_fail + " FAILED"));
                return _fail == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine("EXCEPTION: " + ex.GetType().Name + ": " + ex.Message);
                return 2;
            }
            finally
            {
                try { Directory.Delete(data, true); } catch { }
            }
        }

        // ---------------- P1-1 Resolver.Parse 矩阵 ----------------
        static void ParseCase(string name, string url, UrlKind expectKind, string expectFile)
        {
            ResolvedUrl r = Resolver.Parse(url, Mirrors());
            string detail = "kind=" + r.Kind + " file=" + r.FileName + " owner=" + r.Owner + " repo=" + r.Repo
                          + " ref=" + r.Ref + " path=" + r.Path + " cands=" + r.Candidates.Count
                          + " normalized=" + r.Normalized;
            bool ok = r.Kind == expectKind;
            if (expectFile != null) ok = ok && r.FileName == expectFile;
            Check("Parse: " + name, ok, detail);
        }

        static void ResolverMatrix()
        {
            ParseCase("release asset", "https://github.com/owner/repo/releases/download/v1.0/app.zip", UrlKind.ReleaseAsset, "app.zip");
            ParseCase("release asset 带参数", "https://github.com/owner/repo/releases/download/v1.0/app.zip?raw=1", UrlKind.ReleaseAsset, "app.zip");
            ParseCase("archive refs/heads", "https://github.com/owner/repo/archive/refs/heads/main.zip", UrlKind.Archive, "main.zip");
            ParseCase("archive main.tar.gz", "https://github.com/owner/repo/archive/main.tar.gz", UrlKind.Archive, "main.tar.gz");
            ParseCase("raw", "https://raw.githubusercontent.com/owner/repo/main/dir/file.txt", UrlKind.Raw, "file.txt");
            ParseCase("codeload", "https://codeload.github.com/owner/repo/zip/refs/heads/main", UrlKind.Codeload, null);   // 实际 FileName=main（基线）
            ParseCase("blob", "https://github.com/owner/repo/blob/main/dir/file.txt", UrlKind.BlobPage, null);
            ParseCase("repo page", "https://github.com/owner/repo", UrlKind.RepoPage, null);
            ParseCase("repo page 带锚点", "https://github.com/owner/repo#readme", UrlKind.RepoPage, null);
            ParseCase("repo page 末尾斜杠", "https://github.com/owner/repo/", UrlKind.RepoPage, null);
            ParseCase("gist", "https://gist.github.com/user/abc123", UrlKind.Gist, null);
            ParseCase("git@ 形式", "git@github.com:owner/repo.git", UrlKind.RepoPage, null);   // 实际按仓库页处理（基线）
            ParseCase("空字符串", "", UrlKind.Unknown, null);
            ParseCase("非 GitHub 链接", "https://example.com/a.zip", UrlKind.Unknown, null);
            ParseCase("objects 域名", "https://objects.githubusercontent.com/github-production-release-asset/1/2", UrlKind.Objects, null);
            // ---- 补足到 30 条 ----
            ParseCase("release 无文件名", "https://github.com/o/r/releases/download/v1", UrlKind.ReleaseAsset, null);
            ParseCase("release 文件名含 %20", "https://github.com/o/r/releases/download/v1/app%20v1.zip", UrlKind.ReleaseAsset, null);
            ParseCase("archive refs/tags", "https://github.com/o/r/archive/refs/tags/v1.0.zip", UrlKind.Archive, null);
            ParseCase("archive 直接 tag", "https://github.com/o/r/archive/v1.0.tar.gz", UrlKind.Archive, null);
            ParseCase("raw 带参数", "https://raw.githubusercontent.com/o/r/main/a/b.txt?raw=1", UrlKind.Raw, null);
            ParseCase("blob 带行号锚点", "https://github.com/o/r/blob/main/a.txt#L10", UrlKind.BlobPage, null);
            ParseCase("repo 子路径 issues（基线：Unknown）", "https://github.com/o/r/issues/1", UrlKind.Unknown, null);
            ParseCase("gist 带文件锚点", "https://gist.github.com/u/abc123#file-x", UrlKind.Gist, null);
            ParseCase("大写域名", "https://GITHUB.COM/o/r", UrlKind.RepoPage, null);
            ParseCase("http 协议 archive", "http://github.com/o/r/archive/main.zip", UrlKind.Archive, null);
            ParseCase("前后空格与引号", "  \"https://github.com/o/r\"  ", UrlKind.RepoPage, null);
            ParseCase("HTML 尖括号包裹", "<https://github.com/o/r>", UrlKind.RepoPage, null);
            ParseCase("owner/repo 带连字符下划线", "https://github.com/my-org/my_repo/archive/main.zip", UrlKind.Archive, null);

            // archive HEAD 负向断言（坑 10）：不得把 HEAD 当存档名
            ResolvedUrl headRes = Resolver.Parse("https://github.com/owner/repo/archive/HEAD.zip", Mirrors());
            Check("archive HEAD 不作为下载地址", headRes.Kind != UrlKind.Archive || headRes.FileName != "repo-HEAD.zip",
                "kind=" + headRes.Kind + " file=" + headRes.FileName);

            // 镜像候选：启用镜像的 url 以镜像前缀开头
            ResolvedUrl rel = Resolver.Parse("https://github.com/owner/repo/releases/download/v1.0/app.zip", Mirrors());
            bool mirrorOk = rel.Candidates.Exists(delegate (Candidate c) { return c.IsMirror && c.Url.StartsWith("https://ghfast.top/"); });
            Check("release 生成镜像候选", mirrorOk, "cands=" + rel.Candidates.Count);
        }

        // ---------------- P1-4 HostsFile ----------------
        static void HostsFileMatrix()
        {
            string begin = HostsFile.BeginMark;
            string end = HostsFile.EndMark;

            string[] head = { begin, "1.1.1.1 github.com", end, "8.8.8.8 example.com" };
            List<string> stripHead = HostsFile.StripBlock(head);
            Check("StripBlock: 块在头", stripHead.Count == 1 && stripHead[0] == "8.8.8.8 example.com");
            Check("BlockLineCount: 块在头（含首尾标记=3）", HostsFile.BlockLineCount(head) == 3);

            string[] mid = { "8.8.8.8 example.com", begin, "1.1.1.1 github.com", end, "9.9.9.9 other.com" };
            List<string> stripMid = HostsFile.StripBlock(mid);
            Check("StripBlock: 块在中", stripMid.Count == 2 && stripMid.Contains("8.8.8.8 example.com") && stripMid.Contains("9.9.9.9 other.com"));
            Check("BlockLineCount: 块在中（含首尾标记=3）", HostsFile.BlockLineCount(mid) == 3);

            string[] tail = { "8.8.8.8 example.com", begin, "1.1.1.1 github.com", end };
            List<string> stripTail = HostsFile.StripBlock(tail);
            Check("StripBlock: 块在尾", stripTail.Count == 1 && stripTail[0] == "8.8.8.8 example.com");

            string[] dup = { begin, "1.1.1.1 github.com", end, "8.8.8.8 example.com", begin, "2.2.2.2 github.com", end };
            List<string> stripDup = HostsFile.StripBlock(dup);
            Check("StripBlock: 重复块全删", stripDup.Count == 1 && stripDup[0] == "8.8.8.8 example.com", "count=" + stripDup.Count);

            string[] noEnd = { begin, "1.1.1.1 github.com", "8.8.8.8 example.com" };
            List<string> stripNoEnd = HostsFile.StripBlock(noEnd);
            Check("StripBlock: 缺结束标记（整段删）", stripNoEnd.Count == 0, "count=" + stripNoEnd.Count);

            List<string> block = HostsFile.ExtractBlock(mid);
            Check("ExtractBlock: 块在中", block.Count == 1 && block[0] == "1.1.1.1 github.com");

            Check("HasBlock: 有", HostsFile.HasBlock(begin + "\n1.1.1.1 github.com\n" + end));
            Check("HasBlock: 无", !HostsFile.HasBlock("8.8.8.8 example.com"));
        }

        // ---------------- P1-5 DownloadFeedback ----------------
        static void FeedbackMatrix()
        {
            DownloadFeedback.MarkMirror("ghfast", true);
            DownloadFeedback.MarkMirror("gh-proxy", false);
            double ok = DownloadFeedback.EndpointScore("ghfast", 100);
            double fail = DownloadFeedback.EndpointScore("gh-proxy", 100);
            Check("EndpointScore 成功 < 失败过（分越低越好）", ok < fail, "ok=" + ok + " fail=" + fail);

            string hint404 = DownloadFeedback.HttpHint(404);
            string hint429 = DownloadFeedback.HttpHint(429);
            Check("HttpHint 404 有文案", !string.IsNullOrEmpty(hint404), hint404);
            Check("HttpHint 429 有文案", !string.IsNullOrEmpty(hint429), hint429);

            List<string> errs = new List<string> { "a → HTTP 404", "b → 超时" };
            string sum = DownloadFeedback.SummarizeFailures(errs);
            Check("SummarizeFailures 汇总非空", !string.IsNullOrEmpty(sum), sum);

            // P1-2：SafeFileName 边界
            Check("SafeFileName: 空 -> download", Util.SafeFileName("") == "download");
            Check("SafeFileName: 全空格 -> download", Util.SafeFileName("   ") == "download");
            Check("SafeFileName: 非法字符替换", Util.SafeFileName("a<b>c:d/e\\f|g?h*i.zip") == "a_b_c_d_e_f_g_h_i.zip",
                Util.SafeFileName("a<b>c:d/e\\f|g?h*i.zip"));
            Check("SafeFileName: 超长截断到 180", Util.SafeFileName(new string('x', 300) + ".zip").Length <= 180);
            Check("SafeFileName: 正常名保持不变", Util.SafeFileName("app-v1.2.3.zip") == "app-v1.2.3.zip");
        }

        // ---------------- P1-3 .ghdl 解析 + P1-2 chunk 边界 ----------------
        static void SidecarMatrix()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ghb_p1_ghdl_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(dir);
            try
            {
                string url = "https://github.com/owner/repo/archive/refs/heads/main.zip";
                string path = Path.Combine(dir, "repo.zip");

                // 1) 正常：.part + .ghdl 且 URL 匹配 -> 可信，复用原路径
                File.WriteAllText(path + ".part", "x");
                File.WriteAllText(path + ".ghdl", "{\"url\":\"" + url + "\",\"total\":100,\"chunk\":10,\"done\":[0,1]}");
                Check("CanTrustResume: 正常匹配", DownloadEngine.CanTrustResume(path, url));
                Check("ResumeOrUnique: 可信复用原路径", DownloadEngine.ResumeOrUnique(path, url) == path);

                // 2) URL 不匹配 -> 不可信，换新名（脏残片留在原地）
                Check("CanTrustResume: URL 不匹配", !DownloadEngine.CanTrustResume(path, "https://github.com/owner/repo/archive/refs/heads/dev.zip"));
                string alt = DownloadEngine.ResumeOrUnique(path, "https://github.com/owner/repo/archive/refs/heads/dev.zip");
                Check("ResumeOrUnique: URL 不匹配换新名", alt != path, alt);

                // 3) 坏 JSON -> 不可信
                File.WriteAllText(path + ".ghdl", "{bad json");
                Check("CanTrustResume: 坏 JSON", !DownloadEngine.CanTrustResume(path, url));

                // 4) 缺 .ghdl -> 不可信
                File.Delete(path + ".ghdl");
                Check("CanTrustResume: 缺 .ghdl", !DownloadEngine.CanTrustResume(path, url));

                // 5) PickChunkSize 边界（反射，private static）
                System.Reflection.MethodInfo pcs = typeof(DownloadEngine).GetMethod("PickChunkSize",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                Check("PickChunkSize 方法存在", pcs != null);
                if (pcs != null)
                {
                    Check("PickChunkSize(0)=256K", (long)pcs.Invoke(null, new object[] { 0L }) == 256 * 1024);
                    Check("PickChunkSize(8M-1)=256K", (long)pcs.Invoke(null, new object[] { 8L * 1024 * 1024 - 1 }) == 256 * 1024);
                    Check("PickChunkSize(8M)=512K", (long)pcs.Invoke(null, new object[] { 8L * 1024 * 1024 }) == 512 * 1024);
                    Check("PickChunkSize(64M)=1M", (long)pcs.Invoke(null, new object[] { 64L * 1024 * 1024 }) == 1024 * 1024);
                    Check("PickChunkSize(512M)=2M", (long)pcs.Invoke(null, new object[] { 512L * 1024 * 1024 }) == 2L * 1024 * 1024);
                }

                // 6) BlockLen 边界（反射）
                System.Reflection.MethodInfo bl = typeof(ChunkedDownloader).GetMethod("BlockLen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (bl == null) bl = typeof(DownloadEngine).GetMethod("BlockLen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                Check("BlockLen 方法存在", bl != null);
                if (bl != null)
                {
                    Check("BlockLen(10,4,0)=4", (long)bl.Invoke(null, new object[] { 10L, 4L, 0 }) == 4);
                    Check("BlockLen(10,4,1)=4", (long)bl.Invoke(null, new object[] { 10L, 4L, 1 }) == 4);
                    Check("BlockLen(10,4,2)=2", (long)bl.Invoke(null, new object[] { 10L, 4L, 2 }) == 2);
                    Check("BlockLen(10,4,3)=-2（越界基线，调用方不应越界）", (long)bl.Invoke(null, new object[] { 10L, 4L, 3 }) == -2);
                    // 0/1 字节与 2MB 临界
                    Check("BlockLen(0,chunk,0)=0", (long)bl.Invoke(null, new object[] { 0L, 256L * 1024, 0 }) == 0);
                    Check("BlockLen(1,chunk,0)=1", (long)bl.Invoke(null, new object[] { 1L, 256L * 1024, 0 }) == 1);
                    Check("BlockLen(2M,256K,0)=256K", (long)bl.Invoke(null, new object[] { 2L * 1024 * 1024, 256L * 1024, 0 }) == 256 * 1024);
                    Check("BlockLen(2M,256K,7)=256K", (long)bl.Invoke(null, new object[] { 2L * 1024 * 1024, 256L * 1024, 7 }) == 256 * 1024);
                    Check("BlockLen(2M,256K,8)=0", (long)bl.Invoke(null, new object[] { 2L * 1024 * 1024, 256L * 1024, 8 }) == 0);
                }
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
