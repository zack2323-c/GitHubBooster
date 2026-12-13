using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// 下载任务行。
    /// 视觉结构从上到下：状态图标 + 文件名 + 操作图标 → 吞吐数据 → 进度轨 → 线路信息 + 速度曲线。
    /// 所有数字走等宽字体，横向能对上；操作按钮只画图标，不描边。
    /// </summary>

    public sealed partial class PageDownload : PageBase
    {
        readonly MainForm _main;
        WheelScrollFilter _wheel;
        FlatTextBox _input;
        FlatTextBox _dirBox;
        FlatButton _btnDownload, _btnDir, _btnPaste;
        Segmented _seg;
        FlatButton _btnConn;

        public void RefreshModeHint(int mode)
        {
            int mirrors = _main.Settings.DownloadMirrors().Count;
            int conns = _main.Settings.Connections;
            if (mode == 1)
                Subtitle = "IP 加速 · hosts 优选 IP 直连，单路连接（并发锁定 1）";
            else if (mode == 2)
                Subtitle = "镜像加速 · " + conns + " 路分片全部走镜像前缀，不建立 github.com 直连";
            else
                Subtitle = "自动 · 优先使用镜像（" + mirrors + " 个），" + conns + " 路分片，直连仅作兜底";
            Invalidate();
        }

        Panel _card;
        Panel _list;
        DropZone _empty;
        System.Windows.Forms.Timer _timer;
        ContextMenuStrip _connMenu;   // 【小优化】并发菜单复用，不再每次 new
        int _listOffset;
        int _listContentH;
        readonly List<DownloadItemView> _items = new List<DownloadItemView>();
        public readonly List<DownloadJob> Jobs = new List<DownloadJob>();


        /// <summary>行内布局：两列固定、主按钮贴右，宽度变化时只拉伸输入框。</summary>

        void DoLayout()
        {
            if (_list == null) return;
            int cw = Math.Max(Theme.S(320), Width - Theme.S(Theme.Gutter * 2));
            _card.Bounds = new Rectangle(Theme.S(Theme.Gutter), Theme.S(ContentTop), cw, Theme.S(184));
            LayoutCard();

            int listTop = _card.Bottom + Theme.S(Theme.Gap);
            _list.Location = new Point(Theme.S(Theme.Gutter), listTop);
            _list.Size = new Size(cw, Math.Max(Theme.S(80), Height - listTop - Theme.S(Theme.CardPad)));
            _empty.Bounds = new Rectangle(Theme.S(Theme.Gutter), listTop, cw,
                Math.Max(Theme.S(60), Height - listTop - Theme.S(Theme.CardPad)));
            if (_items.Count == 0) { _list.Visible = false; _empty.Visible = true; }
            RelayoutList();
            foreach (Control c in Controls) { c.Invalidate(); }
        }

        // ---- 下载列表：内容超出才滚，滚轮处理，但不显示滚动条 ----
        int ListScrollMax()
        {
            return Math.Max(0, _listContentH - _list.ClientSize.Height);
        }

        bool ScrollList(int delta)
        {
            int max = ListScrollMax();
            if (max <= 0) { _listOffset = 0; return false; }
            int next = _listOffset + delta;
            if (next < 0) next = 0;
            if (next > max) next = max;
            if (next == _listOffset) return false;
            _listOffset = next;
            RelayoutList();
            return true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_wheel == null) _wheel = new WheelScrollFilter(this, _list, delegate { return _list != null && ListScrollMax() > 0; }, ScrollList);
            Application.AddMessageFilter(_wheel);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_wheel != null) Application.RemoveMessageFilter(_wheel);
            base.OnHandleDestroyed(e);
        }

        public void FocusInput()
        {
            _input.Box.Focus();
            _input.Box.SelectAll();
            try
            {
                string s = Clipboard.GetText();
                if (!string.IsNullOrEmpty(s) && s.StartsWith("http") && _input.Text.Length == 0)
                    _input.Text = s.Trim();
            }
            catch { }
        }

        public bool HasInput() { return _input.Text.Trim().Length > 0; }

        void SaveDirPref(string dir)
        {
            dir = (dir ?? "").Trim();
            if (dir.Length == 0 || !System.IO.Directory.Exists(dir)) return;
            if (dir == _main.Settings.SaveDir) return;
            _main.Settings.SaveDir = dir;
            SettingsService.Save(_main.Settings);
            _main.Toast("下载目录已记住：" + dir);
        }

        public void SetUrl(string url) { _input.Text = (url ?? "").Trim(); }

        static int ModeToIndex(int mode)
        {
            if (mode == 1) return 2;
            if (mode == 2) return 1;
            return 0;
        }

        static int IndexToMode(int index)
        {
            if (index == 2) return 1;
            if (index == 1) return 2;
            return 0;
        }

        /// <summary>切换下载加速线路（0 自动 / 1 IP / 2 镜像）。</summary>
        void SetLineMode(int index)
        {
            int mode = IndexToMode(index);
            _main.Settings.DownloadLineMode = mode;
            SettingsService.Save(_main.Settings);
            _main.OnLineModeChanged();
            // 切线路后旧连接池里的连接可能已经半死（尤其直连 IP 刚失效），
            // 清一次池，避免新引擎复用坏连接看起来像“进度不动”。
            try { HttpEngine.Reset(); } catch { }
            Util.Log("线路模式切换：{0}，HTTP 连接池已重置",
                mode == (int)DownloadMode.IpOnly ? "IP 加速" : mode == (int)DownloadMode.MirrorOnly ? "镜像加速" : "自动推荐");
            RefreshModeHint(mode);
            RefreshModeButtons();
            if (mode == 1)
            {
                bool hostsMissing = !_main.Settings.AutoHosts && !HostsManager.IsApplied();
                bool hostsEnabling = false;
                if (hostsMissing &&
                    ConfirmDialog.Ask(this, "IP 加速需要 hosts 优选",
                        "当前没有启用 hosts 优选，IP 加速会直接使用系统 DNS。\r\n" +
                        "如果 DNS 返回了失效的 GitHub IP（例如 57.155.223.240），进度会一直是 0 B/s。\r\n\r\n" +
                        "是否现在启用 hosts 优选？程序会测速并把 github.com 等域名映射到可用 IP（需要管理员权限）。",
                        "启用 hosts 优选", "暂不"))
                {
                    _main.SetAutoHosts(true);
                    hostsEnabling = true;
                }
                string tip = "IP 加速只走单路直连：并发已锁定为 1";
                if (hostsMissing && !hostsEnabling)
                    tip += "；当前未启用 hosts 优选，系统 DNS 可能返回无效 IP";
                _main.Toast(tip);
            }
        }

        void RefreshModeButtons()
        {
            int m = _main.Settings.DownloadLineMode;
            if (_seg != null)
            {
                _seg.Selected = ModeToIndex(m);
                _seg.Invalidate();
            }
            if (_btnConn != null)
            {
                _btnConn.Enabled = m != 1;
                _btnConn.Text = m == 1 ? "1 路" : _main.Settings.Connections + " 路";
                _btnConn.Invalidate();
            }
            if (_empty != null) _empty.SetStats(_main.Settings.DownloadMirrors().Count, m == 1 ? 1 : _main.Settings.Connections);
        }

        /// <summary>并发连接数选择菜单（原设置页的那个，现在归下载页）。</summary>
        void ShowConnMenu()
        {
            if (_main.Settings.DownloadLineMode == 1)
            {
                _main.Toast("IP 加速只走单路直连，并发固定为 1");
                return;
            }
            // 【小优化】菜单只建一次：原来每次点开都 new 一个且从不 Dispose，反复点会漏句柄
            if (_connMenu == null)
            {
                _connMenu = new ContextMenuStrip();
                _connMenu.Renderer = new DarkMenuRenderer();
                _connMenu.BackColor = Theme.Card;
                _connMenu.ForeColor = Theme.Text;
                _connMenu.ShowImageMargin = false;
                _connMenu.Font = Theme.F(10f);
                foreach (int n in new[] { 4, 5, 8, 12, 16, 24, 32, 48, 64 })
            {
                    int v = n;
                    ToolStripMenuItem it = new ToolStripMenuItem(n + " 路" + (n == 5 ? "（默认）" : ""));
                    it.ForeColor = Theme.Text;
                    it.Click += delegate
                    {
                        _main.Settings.Connections = v;
                        SettingsService.Save(_main.Settings);
                        RefreshModeButtons();
                        RefreshModeHint(_main.Settings.DownloadLineMode);
                        _main.Toast("并发分片数已设为 " + v);
                    };
                    _connMenu.Items.Add(it);
                }
            }
            _connMenu.Show(_btnConn, new Point(0, _btnConn.Height + Theme.S(4)));
        }

        public void StartDownload()
        {
            string url = _input.Text.Trim();
            if (string.IsNullOrEmpty(url)) { _main.Toast("请先粘贴 GitHub 链接"); return; }
            ResolvedUrl r = Resolver.Parse(url, _main.Settings.DownloadMirrors());

            // ---- Gist：Resolver 已经把 Normalized 设成归档地址（<gist>/download），
            //      这里直接用第一次解析结果。以前再拼一次 /download 会变成
            //      /download/download，必然 404。
            if (r.Kind == UrlKind.Gist)
            {
                if (r.Candidates.Count > 0) { AddJob(url, r); return; }
                _main.Toast("无法解析这个 Gist 链接（需要 gist.githubusercontent.com 格式）");
                return;
            }

            if (r.Kind == UrlKind.RepoPage)
            {
                // 【P1-01】仓库页 → 下载 zip。
                //
                // 修复前用的是 /archive/refs/heads/HEAD.zip —— 实测 404，
                // 因为 HEAD 不是真实分支名。GitHub 支持的是 /archive/HEAD.zip，
                // 它会自动使用仓库的默认分支。
                string zip = r.Normalized.TrimEnd('/') + "/archive/HEAD.zip";
                ResolvedUrl z = Resolver.Parse(zip, _main.Settings.DownloadMirrors());
                if (z.FileName.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) < 0)
                    z.FileName = (string.IsNullOrEmpty(r.Repo) ? "repo" : r.Repo) + ".zip";
                AddJob(url, z);
                return;
            }

            // 【P1-6】GitHub 子页面（tree/issues/pull/wiki/actions）不是文件：
            // tree 转成 archive zip；其余直接提示，避免把 300KB 的 HTML 存成 main。
            if (r.Kind == UrlKind.Unknown)
            {
                Uri nu;
                if (Uri.TryCreate(r.Normalized, UriKind.Absolute, out nu) &&
                    (nu.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                     nu.Host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase)))
                {
                    string[] seg = nu.AbsolutePath.Trim('/').Split('/');
                    string sub = seg.Length > 2 ? seg[2].ToLowerInvariant() : "";
                    if (sub == "tree" && seg.Length > 3)
                    {
                        string refName = seg[3];
                        string zip = r.Normalized.Split('?')[0].TrimEnd('/');
                        int treeAt = zip.IndexOf("/tree/" + refName, StringComparison.OrdinalIgnoreCase);
                        if (treeAt > 0)
                        {
                            zip = zip.Substring(0, treeAt) + "/archive/" + refName + ".zip";
                            ResolvedUrl z = Resolver.Parse(zip, _main.Settings.DownloadMirrors());
                            if (z.FileName.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) < 0)
                                z.FileName = (string.IsNullOrEmpty(r.Repo) ? "repo" : r.Repo) + "-" + refName + ".zip";
                            AddJob(url, z);
                            return;
                        }
                    }
                    else if (sub == "releases")
                    {
                        _main.Toast(string.IsNullOrEmpty(r.Hint) ? "这是发布页，不是文件；请复制具体资产链接" : r.Hint);
                        return;
                    }
                    else if (sub == "issues" || sub == "pull" || sub == "pulls" || sub == "wiki" ||
                             sub == "actions" || sub == "discussions" || sub == "settings" || sub == "network" ||
                             sub == "commits" || sub == "branches" || sub == "tags" || sub == "compare" ||
                             sub == "stargazers" || sub == "forks" || sub == "graphs" || sub == "projects" ||
                             sub == "pulse" || sub == "security" || sub == "packages")
                    {
                        _main.Toast("这是 GitHub 网页（" + sub + "），不是可下载文件；源码可在仓库页下载 zip，或去「克隆」页");
                        return;
                    }
                }
            }

            if (r.Candidates.Count == 0) { _main.Toast("无法识别的链接"); return; }
            // 【严格模式】手动选了哪条路就只走哪条路；但不能只弹一句死提示，
            // 否则签名直链在「镜像加速」下会完全没法下。零候选时让用户明确选择
            // 「改用自动推荐」，不确认就取消——仍然不会偷偷回退。
            if (_main.Settings.DownloadLineMode == 2 && !HasMirrorCandidate(r))
            {
                bool signed = r.Kind == UrlKind.Objects;
                bool expired = signed && Resolver.IsSignedUrlExpired(r.Normalized);
                int mirrorCount = _main.Settings.DownloadMirrors().Count;
                string title = signed ? (expired ? "签名失效" : "签名直链只能直连") : "此链接不能走镜像";
                string why;
                if (signed)
                {
                    if (expired)
                    {
                        why = "这条 release-assets 签名直链已经过期（se/ske 或 JWT 已失效）。\r\n";
                        why += "镜像无法代理；IP 直连仍可尝试，如果直连返回 HTTP 618，再回 GitHub 重新复制原始链接。";
                    }
                    else
                    {
                        why = "这条链接是 GitHub 的 release-assets 签名直链：授权参数只对直连有效，镜像前缀无法代理。\r\n";
                        if (mirrorCount > 0)
                            why += "镜像线路本身可用：当前 " + mirrorCount + " 个下载镜像启用，换普通 releases/download 链接仍会正常使用。\r\n";
                        else
                            why += "当前下载镜像全部被禁用；不过这条签名直链本身也只能直连。\r\n";
                        why += "签名有有效期（几分钟到一小时不等），过期后大文件走直连也会出现 HTTP 618。\r\n";
                        why += "想继续走镜像：请粘贴原始 https://github.com/<owner>/<repo>/releases/download/<tag>/<file> 链接。";
                    }
                }
                else
                {
                    why = "当前链接没有可用的镜像候选（镜像可能已全部禁用）。";
                }
                Util.Log("提示：镜像加速遇到无镜像候选（签名直链={0}，签名过期={1}，启用镜像={2}），已提示用户不会偷偷直连",
                    signed, expired, mirrorCount);
                if (expired)
                {
                    if (ConfirmDialog.Ask(this, title,
                            why + "\r\n\r\n是否改用「IP 加速」走直连尝试？",
                            "改用 IP 加速", "取消"))
                    {
                        _main.Settings.DownloadLineMode = 1;
                        SettingsService.Save(_main.Settings);
                        _main.OnLineModeChanged();
                        RefreshModeHint(1);
                        RefreshModeButtons();
                        StartDownload();
                    }
                    return;
                }
                if (ConfirmDialog.Ask(this, title,
                        why + "\r\n\r\n是否改用「自动推荐」下载？",
                        "改用自动推荐", "取消"))
                {
                    _main.Settings.DownloadLineMode = 0;
                    SettingsService.Save(_main.Settings);
                    _main.OnLineModeChanged();
                    RefreshModeHint(0);
                    RefreshModeButtons();
                    StartDownload();
                }
                return;
            }
            if (_main.Settings.DownloadLineMode == 1 && !HasDirectCandidate(r))
            {
                if (ConfirmDialog.Ask(this, "此链接没有直连",
                        "当前链接没有可用的直连候选。\r\n\r\n是否改用「自动推荐」下载？",
                        "改用自动推荐", "取消"))
                {
                    _main.Settings.DownloadLineMode = 0;
                    SettingsService.Save(_main.Settings);
                    _main.OnLineModeChanged();
                    RefreshModeHint(0);
                    RefreshModeButtons();
                    StartDownload();
                }
                return;
            }
            if (r.Kind == UrlKind.Objects)
            {
                if (Resolver.IsSignedUrlExpired(r.Normalized))
                {
                    // 不再一看到过期就拒绝：IP 直连仍可能成功，让引擎实际试一次；
                    // 真返回 618 时再由引擎给“签名失效”提示。
                    _main.Toast("签名直链已过期：镜像无法代理，将尝试 IP 直连；若返回 618 请重新复制链接");
                    Util.Log("提示：检测到过期签名直链（Objects），仍允许 IP 直连尝试");
                }
                else
                {
                    _main.Toast("签名直链只能直连（镜像不参与）；大文件建议改用原始 releases/download 链接");
                    Util.Log("提示：检测到签名直链（Objects），只能直连；建议使用原始 releases/download 链接");
                }
            }
            AddJob(url, r);
        }

        static bool HasMirrorCandidate(ResolvedUrl r)
        {
            if (r == null || r.Candidates == null) return false;
            for (int i = 0; i < r.Candidates.Count; i++)
                if (r.Candidates[i] != null && r.Candidates[i].IsMirror) return true;
            return false;
        }

        static bool HasDirectCandidate(ResolvedUrl r)
        {
            if (r == null || r.Candidates == null) return false;
            for (int i = 0; i < r.Candidates.Count; i++)
                if (r.Candidates[i] != null && !r.Candidates[i].IsMirror) return true;
            return false;
        }

        void AddJob(string originalUrl, ResolvedUrl r)
        {
            // 【P2-11】同一 URL 已有活动任务：只提示，不新建（避免多个任务抢同一个 .part）
            foreach (DownloadJob j in Jobs)
            {
                // 【P3-8】暂停中的任务也要算：否则暂停后再粘同一链接会建第二个任务抢同一个 .part
                if (j != null && (j.IsActive || j.Status == JobStatus.Paused) && string.Equals(j.NormalizedUrl, r.Normalized, StringComparison.OrdinalIgnoreCase))
                {
                    ToastUi("该链接已在下载列表中，无需重复添加");
                    return;
                }
            }

            DownloadJob job = new DownloadJob();
            job.InputUrl = originalUrl;
            job.NormalizedUrl = r.Normalized;
            job.Resolved = r;   // 【P1-02】保存解析结果，RunJob/重试都用它
            job.FileName = Util.SafeFileName(string.IsNullOrEmpty(r.FileName) ? "download" : r.FileName);
            job.Cts = new CancellationTokenSource();
            Jobs.Add(job);

            DownloadItemView item = new DownloadItemView(job);
            item.RetryRequested += delegate { Retry(item); };
            item.ContinueRequested += delegate { ContinueJob(item); };
            item.RemoveRequested += delegate
            {
                // × = 彻底清理：先从列表移除（界面立刻有反馈），
                // 再在后台删文件——删除要重试、要等句柄释放，放 UI 线程会卡界面。
                Jobs.Remove(job);
                _items.Remove(item);
                _list.Controls.Remove(item);
                item.Dispose();
                RelayoutList();

                DownloadJob target = job;
                System.Threading.Tasks.Task.Run(delegate { DeleteJobFiles(target); });
            };
            _items.Add(item);
            _list.Controls.Add(item);
            RelayoutList();

            _input.Text = "";
            RunJob(job);
        }

        void RunJob(DownloadJob job)
        {
            DownloadEngine eng = new DownloadEngine();
            eng.OnUpdate = delegate (DownloadJob j)
            {
                try { BeginInvoke(new Action(delegate { RefreshItems(); })); } catch { }
            };

            // 【P1-02】优先使用创建任务时保存的解析结果。
            // 重新 Parse(job.InputUrl) 会把"仓库页"再次解析成 RepoPage（HTML），
            // 而任务实际要下的是 archive zip —— 重解析等于把 P1-01 的修正丢掉了。
            ResolvedUrl r = job.Resolved ?? Resolver.Parse(job.InputUrl, _main.Settings.DownloadMirrors());
            if (job.Resolved == null) job.Resolved = r;

            string dir = _dirBox.Text.Trim();
            if (dir.Length == 0 || !System.IO.Directory.Exists(dir)) dir = _main.Settings.SaveDir;
            int conns = _main.Settings.Connections;
            DownloadMode mode = (DownloadMode)Math.Max(0, Math.Min(2, _main.Settings.DownloadLineMode));
            // 规格：IP 加速模式强制单连接（镜像才允许并发分摊）
            if (mode == DownloadMode.IpOnly) conns = 1;

            // 【修复】同一个任务只允许一个引擎在跑。
            // 以前这里直接 new 一个 CTS，重入时（连点「继续」/重复触发）旧引擎不会被取消，
            // 两个引擎并发写同一个 .part，还同时往 job.DoneBytes 里累加，
            // 界面就会出现「92.8 MB / 88.6 MB、100% 却还在下载」的假进度。
            job.RunSeq++;   // 【P0-2】新轮次：旧引擎的收尾将按 RunSeq 被忽略
            CancellationTokenSource prev = job.Cts;
            if (prev != null) { try { prev.Cancel(); } catch { } }
            job.Cts = new CancellationTokenSource();
            CancellationToken ct = job.Cts.Token;
            System.Threading.Tasks.Task.Run(async delegate
            {
                await eng.RunAsync(job, r, dir, conns, mode, ct).ConfigureAwait(false);
                try { BeginInvoke(new Action(delegate { RefreshItems(); })); } catch { }
            });
        }

        /// <summary>
        /// 删除任务相关的磁盘文件：临时文件 + 已下载的成品。
        /// 由「×」按钮调用（用户明确要"从列表移除并删掉文件"）。
        /// </summary>
        void DeleteJobFiles(DownloadJob job)
        {
            if (job == null) return;

            if (job.IsActive)
            {
                job.CancelAndDelete = true;
                // 【P1-10】给引擎一点时间真正退出，否则它可能刚好在 FinalizeFile，
                // 文件删掉之后又被它 move 回来（"已删除的文件复活"）。
                job.Cancelled = true;
                try { if (job.Cts != null) job.Cts.Cancel(); } catch { }
                System.Threading.Thread.Sleep(250);
            }

            List<string> gone = new List<string>();
            List<string> targets = new List<string>();
            if (!string.IsNullOrEmpty(job.SavePath))
            {
                // 【P1-5】× 只删未完成的临时文件；已下载的成品必须由用户显式确认后才能删，
                // 否则误点一下就把下好的大文件删了。
                targets.Add(job.SavePath + ".part");
                targets.Add(job.SavePath + ".ghdl");
            }

            foreach (string p in targets)
            {
                bool existed = File.Exists(p);
                string delErr;
                if (!Util.DeleteWithRetry(p, out delErr))
                {
                    if (!string.IsNullOrEmpty(delErr)) Util.Log("删除文件失败: " + p + " — " + delErr);
                    continue;
                }
                if (existed) { gone.Add(Path.GetFileName(p)); Util.Log("删除任务文件：" + p); }
            }

            if (gone.Count > 0) ToastUi("已删除 " + string.Join("、", gone.ToArray()));
            else ToastUi("已从列表移除");
        }

        /// <summary>
        /// 【P1-4】关闭程序时取消所有下载并等待收尾（最多 ms 毫秒）。
        /// 不等待的话进程退出会丢掉 worker 的缓冲区，留下「sidecar 说完成、实际只写一半」的假断点。
        /// </summary>
        public void CancelAllAndWait(int ms)
        {
            int deadline = Environment.TickCount + ms;
            foreach (DownloadJob j in Jobs)
            {
                if (j == null) continue;
                try { j.PauseRequested = false; if (j.Cts != null) j.Cts.Cancel(); } catch { }
            }
            while (Environment.TickCount < deadline)
            {
                // 【P3-11】已经在收尾（SHA256/保存）的任务也算「还没完」，否则 2 秒会打断 92MB 的校验
                bool anyActive = false;
                foreach (DownloadJob j in Jobs)
                {
                    if (j == null) continue;
                    // 【P3】用最终状态标记判断，不再匹配「保存」文案（保存失败的历史任务会让每次退出都白等 5 秒）
                    if (j.IsActive || j.Finalizing)
                    { anyActive = true; break; }
                }
                if (!anyActive) break;
                System.Threading.Thread.Sleep(50);
            }
        }

        /// <summary>从任意线程安全地弹提示（Toast 会碰控件，必须回 UI 线程）</summary>
        void ToastUi(string msg)
        {
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(new Action(delegate { _main.Toast(msg); }));
                else _main.Toast(msg);
            }
            catch { }
        }

        /// <summary>暂停后继续：重新跑一次引擎，断点会被 ResumeOrUnique 认出来并续传</summary>
        void ContinueJob(DownloadItemView item)
        {
            DownloadJob job = item.Job;
            if (job.IsActive) return;   // 已经在跑了（连点播放键），别再起第二个引擎
            job.PauseRequested = false;
            job.CancelAndDelete = false;
            job.Error = "";
            DownloadJobState.Queued(job, null);
            job.Message = "继续下载…";
            // 【P0-1】不要在这里提前换 CTS：RunJob 需要拿到真正的旧 CTS 才能取消旧引擎
            RunJob(job);
        }

        void Retry(DownloadItemView item)
        {
            DownloadJob old = item.Job;
            // 先让旧引擎停下，但不在 UI 线程上等它——
            // 这里只取消，真正的"等句柄释放"由新引擎的 CanWrite/换名逻辑兜底。
            try { if (old.Cts != null) old.Cts.Cancel(); } catch { }
            old.PauseRequested = false;
            old.CancelAndDelete = false;

            DownloadJob job = new DownloadJob();
            job.InputUrl = old.InputUrl;
            job.NormalizedUrl = old.NormalizedUrl;
            job.FileName = old.FileName;
            job.SavePath = old.SavePath;
            job.Resolved = old.Resolved;   // 【P1-4】复用解析结果，避免仓库页重试时下成 HTML
            job.Cts = new CancellationTokenSource();
            Jobs.Remove(old);
            Jobs.Add(job);
            item.Job = job;
            RunJob(job);
        }

        void RelayoutList()
        {
            if (_list == null) return;
            int y = 0;
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                DownloadItemView it = _items[i];
                it.Width = _list.ClientSize.Width - Theme.S(2);
                it.Left = 0;
                it.Top = y;
                y += it.Height + Theme.S(Theme.Tight);
            }
            _listContentH = y;
            int max = ListScrollMax();
            if (max <= 0) _listOffset = 0;
            else if (_listOffset > max) _listOffset = max;

            if (_listOffset > 0)
                foreach (DownloadItemView it in _items) it.Top -= _listOffset;

            _empty.Visible = _items.Count == 0;
            _list.Visible = _items.Count > 0;
        }

        void RefreshItems()
        {
            foreach (DownloadItemView it in _items) it.Refresh2();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            DoLayout();
            RelayoutList();
        }
    }

    /// <summary>
    /// 下载页空状态：拖入链接即可开始。
    /// 不画虚线框（视觉噪音），只用居中的图标 + 三类支持的链接 + 一行运行参数。
    /// </summary>
    public sealed class DropZone : Control
    {
        public Action<string> Dropped;
        bool _hot;
        int _mirrors = 13, _conns = 5;

        public DropZone()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            AllowDrop = true;
            TabStop = false;

            DragEnter += delegate (object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.Text))
                {
                    e.Effect = DragDropEffects.Copy;
                    _hot = true;
                    Invalidate();
                }
            };
            DragLeave += delegate { _hot = false; Invalidate(); };
            DragDrop += delegate (object s, DragEventArgs e)
            {
                _hot = false;
                Invalidate();
                if (Dropped != null) Dropped((string)e.Data.GetData(DataFormats.Text));
            };
        }

        public void SetStats(int mirrors, int conns)
        {
            _mirrors = mirrors;
            _conns = conns;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            if (_hot)
            {
                Theme.FillRound(g, new Rectangle(0, 0, Width, Height), Theme.S(10), Theme.Alpha(Theme.Accent, 18));
            }

            int cx = Width / 2;
            // 空状态在剩余空间里居中，比贴顶更稳（下方留白不再显得头重脚轻）
            int top = (Height - Theme.S(126)) / 2 - Theme.S(4);
            if (top < Theme.S(16)) top = Theme.S(16);

            int iconBox = Theme.S(22);
            Icons.Draw(g, Icons.Kind.Download, new Rectangle(cx - iconBox / 2, top, iconBox, iconBox),
                _hot ? Theme.Accent : Theme.TextMute, Theme.SF(1.5f));

            Ui.Text(g, _hot ? "松开鼠标开始下载" : "拖入链接开始下载",
                new Rectangle(Theme.S(24), top + Theme.S(36), Width - Theme.S(48), Theme.S(24)),
                _hot ? Theme.Text : Theme.TextDim, UiRole.H2, Ui.Center);

            Ui.Text(g, "release 资源 · /archive 压缩包 · 仓库主页（自动打包默认分支）",
                new Rectangle(Theme.S(24), top + Theme.S(64), Width - Theme.S(48), Theme.S(18)),
                Theme.TextMute, UiRole.Small, Ui.Center);

            string stats = _mirrors + " 个镜像  ·  " + _conns + " 路分片  ·  .ghdl 断点续传";
            Ui.Text(g, stats, new Rectangle(Theme.S(24), top + Theme.S(88), Width - Theme.S(48), Theme.S(18)),
                Theme.TextMute, UiRole.MonoSmall, Ui.Center);
        }
    }
}
