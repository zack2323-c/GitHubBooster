using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GhBooster
{
    public enum UrlKind
    {
        Unknown,
        ReleaseAsset,   // /releases/download/tag/file
        Archive,        // /archive/refs/heads/main.zip  | /archive/main.tar.gz
        Raw,            // raw.githubusercontent.com/...
        Codeload,       // codeload.github.com/...
        Objects,        // objects.githubusercontent.com / release-assets
        RepoPage,       // github.com/owner/repo
        BlobPage,       // github.com/owner/repo/blob/ref/path
        Gist
    }

    public sealed class Candidate
    {
        public string Url;
        public string Source;   // 显示用：直连 / ghfast ...
        public bool IsMirror;
        public Candidate(string url, string source, bool mirror) { Url = url; Source = source; IsMirror = mirror; }
    }

    public sealed class ResolvedUrl
    {
        public string Original;
        public string Normalized;      // 规范化后的 github url
        public UrlKind Kind = UrlKind.Unknown;
        public string FileName;        // 建议文件名（可能为空，稍后由响应头补）
        public string Owner = "";
        public string Repo = "";
        public string Ref = "";
        public string Path = "";
        public List<Candidate> Candidates = new List<Candidate>();
        public string Hint = "";

        public bool IsResolvable
        {
            get { return Kind == UrlKind.ReleaseAsset || Kind == UrlKind.Archive || Kind == UrlKind.Raw || Kind == UrlKind.Codeload || Kind == UrlKind.Objects; }
        }
    }

    public static class Resolver
    {
        static readonly Regex ReGithub = new Regex(@"^https?://(?:www\.)?github\.com/([^/\s]+)/([^/\s?#]+)(?:/(.*))?$", RegexOptions.IgnoreCase);
        static readonly Regex ReRaw = new Regex(@"^https?://raw\.githubusercontent\.com/([^/\s]+)/([^/\s]+)/([^/\s]+)/(.+)$", RegexOptions.IgnoreCase);
        static readonly Regex ReBlob = new Regex(@"^https?://(?:www\.)?github\.com/([^/\s]+)/([^/\s]+)/blob/([^/\s]+)/(.+)$", RegexOptions.IgnoreCase);
        static readonly Regex ReGist = new Regex(@"^https?://gist\.github\.com/", RegexOptions.IgnoreCase);

        /// <summary>把各种 GitHub 链接规范化并生成候选下载地址</summary>
        public static ResolvedUrl Parse(string input, IList<MirrorDef> mirrors)
        {
            ResolvedUrl r = new ResolvedUrl();
            if (string.IsNullOrEmpty(input)) return r;
            string url = input.Trim().Trim('"', '\'', '<', '>');
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (url.StartsWith("git@github.com:", StringComparison.OrdinalIgnoreCase))
                    url = "https://github.com/" + url.Substring("git@github.com:".Length);
                else if (url.StartsWith("github.com/", StringComparison.OrdinalIgnoreCase))
                    url = "https://" + url;
                else return r;
            }
            url = url.Replace(" ", "%20");

            // 【P0】签名 blob 必须保留 query：release-assets / objects / codeload 的
            // sp/sig/jwt/rscd（以及 codeload 的 token）全在 query 里，删掉就只剩裸路径，
            // 所有线路都会请求到一个 404/HTML 页，表现为「所有线路都返回网页错误页」。
            bool keepQuery =
                url.IndexOf("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                url.IndexOf("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                url.IndexOf("codeload.github.com", StringComparison.OrdinalIgnoreCase) >= 0;

            // 【P1-03】页面类 URL 仍然清洗：去 query、hash、.git 后缀
            try
            {
                if (!keepQuery)
                {
                    int qi = url.IndexOf('?');
                    if (qi >= 0) url = url.Substring(0, qi);
                    int hi = url.IndexOf('#');
                    if (hi >= 0) url = url.Substring(0, hi);
                    url = url.TrimEnd('/');
                    if (url.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                        url = url.Substring(0, url.Length - 4);
                }
                else
                {
                    // 签名 URL 只去掉 #片段，query 原样保留
                    int hi = url.IndexOf('#');
                    if (hi >= 0) url = url.Substring(0, hi);
                }
            }
            catch { }

            r.Original = url;

            Match mRaw = ReRaw.Match(url);
            Match mBlob = ReBlob.Match(url);
            Match mGh = ReGithub.Match(url);

            if (mRaw.Success)
            {
                r.Kind = UrlKind.Raw;
                r.Owner = mRaw.Groups[1].Value;
                r.Repo = mRaw.Groups[2].Value;
                r.Ref = mRaw.Groups[3].Value;
                r.Path = mRaw.Groups[4].Value;
                r.Normalized = url;
                r.FileName = LastSegment(r.Path);
                return Finish(r, mirrors);
            }

            if (mBlob.Success)
            {
                r.Kind = UrlKind.BlobPage;
                r.Owner = mBlob.Groups[1].Value;
                r.Repo = mBlob.Groups[2].Value;
                r.Ref = mBlob.Groups[3].Value;
                r.Path = mBlob.Groups[4].Value;
                r.Normalized = "https://raw.githubusercontent.com/" + r.Owner + "/" + r.Repo + "/" + r.Ref + "/" + r.Path;
                r.FileName = LastSegment(r.Path);
                r.Hint = "已自动转换为 raw 地址下载";
                return Finish(r, mirrors);
            }

            if (mGh.Success)
            {
                r.Owner = mGh.Groups[1].Value;
                r.Repo = mGh.Groups[2].Value;
                string rest = mGh.Groups[3].Value ?? "";

                if (rest.StartsWith("releases/download/", StringComparison.OrdinalIgnoreCase))
                {
                    r.Kind = UrlKind.ReleaseAsset;
                    r.Normalized = url;
                    r.FileName = LastSegment(rest);
                    return Finish(r, mirrors);
                }
                if (rest.StartsWith("archive/", StringComparison.OrdinalIgnoreCase))
                {
                    r.Kind = UrlKind.Archive;
                    r.Normalized = url;
                    r.FileName = LastSegment(rest);
                    if (!r.FileName.Contains("."))
                        r.FileName = r.Repo + "-" + r.FileName + ".zip";
                    return Finish(r, mirrors);
                }
                if (rest.StartsWith("raw/", StringComparison.OrdinalIgnoreCase))
                {
                    string[] parts = rest.Split('/');
                    // 【P1-5】raw/<ref>/<文件> 只有 3 段（顶层文件最常见），原来是 >=4 导致落成 Unknown，
                    // 结果把仓库网页 HTML 存成 README.md。
                    if (parts.Length >= 3)
                    {
                        r.Kind = UrlKind.Raw;
                        r.Ref = parts[1];
                        r.Path = string.Join("/", parts, 2, parts.Length - 2);
                        r.Normalized = "https://raw.githubusercontent.com/" + r.Owner + "/" + r.Repo + "/" + r.Ref + "/" + r.Path;
                        r.FileName = LastSegment(r.Path);
                        r.Hint = "已自动转换为 raw 地址下载";
                        return Finish(r, mirrors);
                    }
                }
                if (rest.Length == 0)
                {
                    r.Kind = UrlKind.RepoPage;
                    r.Normalized = url;
                    r.FileName = r.Repo + ".zip";
                    r.Hint = "这是仓库页面：可直接下载源码压缩包，或复制仓库地址去「克隆」页";
                    return Finish(r, mirrors);
                }
                if (rest.StartsWith("releases", StringComparison.OrdinalIgnoreCase))
                {
                    // 【P3-10】releases / releases/latest / releases/tag/... 是发布列表页，不是文件。
                    // 以前当成仓库页 → 下载整个源码 zip，用户以为在下 release。
                    r.Kind = UrlKind.Unknown;
                    r.Normalized = url;
                    r.FileName = r.Repo + "-release";
                    r.Hint = "这是发布页，不是文件；请在 releases 页面里选择具体资产（.exe/.zip）链接";
                    return Finish(r, mirrors);
                }
                r.Kind = UrlKind.Unknown;
                r.Normalized = url;
                r.FileName = LastSegment(url);
                return Finish(r, mirrors);
            }

            if (ReGist.IsMatch(url))
            {
                r.Kind = UrlKind.Gist;
                // 【P1-03】Gist 不能直接下页面 HTML。
                // GitHub 的 Gist 归档地址是 <gist url>/download（返回 zip）。
                // 之前 Normalized = 页面 URL，结果下回来的是 HTML 却命名为 .zip。
                string gistBase = url.TrimEnd('/');
                r.Normalized = gistBase + "/download";
                r.FileName = LastSegment(gistBase);
                if (string.IsNullOrEmpty(r.FileName)) r.FileName = "gist";
                r.FileName += ".zip";
                r.Hint = "Gist：将下载为 zip 压缩包";
                return Finish(r, mirrors);
            }
            if (url.IndexOf("codeload.github.com", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.Kind = UrlKind.Codeload;
                r.Normalized = url;
                r.FileName = LastSegment(url);
                return Finish(r, mirrors);
            }
            if (url.IndexOf("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                url.IndexOf("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                r.Kind = UrlKind.Objects;
                r.Normalized = url;
                // 【P2】签名 URL 的最后一段是 UUID；优先从 query 的 rscd/response-content-disposition 取文件名
                string name = SignedFileName(url);
                if (string.IsNullOrEmpty(name)) name = LastSegmentPath(url);
                if (LooksLikeGuid(name)) name = "download";
                r.FileName = name;
                return Finish(r, mirrors);
            }

            // 普通直链
            r.Kind = UrlKind.Unknown;
            r.Normalized = url;
            r.FileName = LastSegment(url);
            return Finish(r, mirrors);
        }

        static ResolvedUrl Finish(ResolvedUrl r, IList<MirrorDef> mirrors)
        {
            // 按最终 URL 去重：用户可能自己加了一个和内置镜像前缀完全相同的条目，
            // 不去重的话候选里会出现两条一样的地址，白占探测和并发名额。
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            r.Candidates.Add(new Candidate(r.Normalized, "直连", false));
            seen.Add(r.Normalized);

            // 【P1】Objects 是带签名的临时 blob，镜像前缀不支持；加镜像只会做无效请求，
            // 还会把「直连失败」伪装成「所有镜像都限流」。
            if (r.Kind == UrlKind.Objects) return r;

            if (mirrors != null && r.IsGitHubHost())
            {
                foreach (MirrorDef m in mirrors)
                {
                    if (!m.Enabled) continue;
                    string built = m.Build(r.Normalized);
                    if (string.IsNullOrEmpty(built) || !seen.Add(built)) continue;
                    r.Candidates.Add(new Candidate(built, m.Name, true));
                }
                // jsDelivr：仅 raw 且路径不含特殊字符时可用（文件 <= 20MB）
                if (r.Kind == UrlKind.Raw && !string.IsNullOrEmpty(r.Ref))
                {
                    string jd = "https://fastly.jsdelivr.net/gh/" + r.Owner + "/" + r.Repo + "@" + r.Ref + "/" + r.Path;
                    if (seen.Add(jd)) r.Candidates.Add(new Candidate(jd, "jsDelivr", true));
                }
            }
            return r;
        }

        static bool IsGitHubHost(this ResolvedUrl r)
        {
            string u = r.Normalized ?? "";
            return u.IndexOf("github.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   u.IndexOf("githubusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>从签名 URL 的 query 里取文件名：?rscd=attachment; filename=xxx 或 response-content-disposition</summary>
        static string SignedFileName(string u)
        {
            int q = u.IndexOf('?');
            if (q < 0) return null;
            string query = u.Substring(q + 1);
            Match m = Regex.Match(query, @"filename=([^&;]+)", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            string name = m.Groups[1].Value.Trim('"', '\'');
            try { name = Uri.UnescapeDataString(name); } catch { }
            return string.IsNullOrEmpty(name) ? null : name;
        }

        /// <summary>URL 路径的最后一段（去掉 query）。</summary>
        static string LastSegmentPath(string u)
        {
            string p = u;
            int q = p.IndexOf('?');
            if (q >= 0) p = p.Substring(0, q);
            p = p.TrimEnd('/');
            int i = p.LastIndexOf('/');
            string seg = i >= 0 ? p.Substring(i + 1) : p;
            try { seg = Uri.UnescapeDataString(seg); } catch { }
            return seg;
        }

        /// <summary>是否像一个 GUID（签名 blob 的路径最后一段）。</summary>
        static bool LooksLikeGuid(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            return Regex.IsMatch(s, @"^[0-9a-fA-F]{8}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{12}(\.[A-Za-z0-9]+)?$");
        }

        public static string LastSegment(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.TrimEnd('/');
            int i = s.LastIndexOf('/');
            string seg = i >= 0 ? s.Substring(i + 1) : s;
            int q = seg.IndexOf('?');
            if (q >= 0) seg = seg.Substring(0, q);
            try { seg = Uri.UnescapeDataString(seg); } catch { }
            return seg;
        }
    }
}
