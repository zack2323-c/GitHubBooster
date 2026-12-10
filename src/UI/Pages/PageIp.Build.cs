using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GhBooster
{
    public sealed partial class PageIp
    {
        public PageIp(MainForm main)
        {
            _main = main;
            Title = "IP 优选";
            Subtitle = "hosts 中生效的 GitHub 域名，与实时 TCP 443 握手延迟（0–" + MaxMs + " ms 轴）";

            _main.OnProbeProgress = delegate (string domain, string ip)
            {
                try { BeginInvoke(new Action(delegate { ApplyProgress(domain, ip); })); } catch { }
            };
            _main.OnProbeFinished = delegate (System.Collections.Generic.List<HostsManager.Entry> list)
            {
                try { BeginInvoke(new Action(delegate { ApplyPreview(list); })); } catch { }
            };
            _main.OnProbeMeasured = delegate (System.Collections.Generic.List<HostsManager.Entry> list)
            {
                try { BeginInvoke(new Action(delegate { ApplyMeasured(list); })); } catch { }
            };
            _main.OnHostsSilentUpdate = delegate (System.Collections.Generic.List<HostsManager.Entry> list)
            {
                try { BeginInvoke(new Action(delegate { UpdateRowsInPlace(list); })); } catch { }
            };

            // ---- 顶部卡片 ----
            _head = new Panel();
            _head.BackColor = Theme.Card;
            _head.Paint += delegate (object s, PaintEventArgs e) { PaintHead(e.Graphics, _head.Width); };
            Controls.Add(_head);

            _btnRefresh = new FlatButton();
            _btnRefresh.Text = "刷新 IP";
            _btnRefresh.Primary = true;
            _btnRefresh.Click += delegate { RefreshIpNow(); };
            _head.Controls.Add(_btnRefresh);

            _btnEditHosts = new FlatButton();
            _btnEditHosts.Text = "编辑 hosts";
            _head.Controls.Add(_btnEditHosts);
            _btnEditHosts.Click += delegate
            {
                string msg;
                if (!HostsManager.OpenInEditor(out msg))
                    MessageBox.Show(this, "打开失败：\r\n\r\n" + msg, "打开 hosts",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            _btnResetHosts = new FlatButton();
            _btnResetHosts.Text = "还原 hosts";
            _btnResetHosts.Danger = true;
            _head.Controls.Add(_btnResetHosts);
            _btnResetHosts.Click += delegate
            {
                if (MessageBox.Show(this,
                    "这会把 hosts 文件恢复成 Windows 初始状态：\r\n\r\n" +
                    "· 本程序写入的 GitHub 优选条目会被清掉\r\n" +
                    "· 你自己加的其他条目也会被清掉\r\n" +
                    "· 原文件会先备份为 hosts.bak-时间戳\r\n\r\n" +
                    "确定要继续吗？",
                    "还原 hosts", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

                _main.Toast("正在还原 hosts…（会请求管理员权限）");
                _main.CancelHostsPipeline();

                System.Threading.Tasks.Task.Run(delegate
                {
                    string msg = "";
                    bool ok = false;
                    try { ok = HostsManager.RestoreDefault(out msg); }
                    catch (Exception ex) { msg = ex.Message; }

                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (ok)
                            {
                                RefreshAll();
                                _main.Toast("hosts 已还原为默认");
                            }
                            else
                            {
                                MessageBox.Show(this, "还原失败：\r\n\r\n" + msg, "还原 hosts",
                                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        }));
                    }
                    catch { }
                });
            };

            // ---- 表格 ----
            _list = new Panel();
            _list.BackColor = Theme.Bg;
            _list.AutoScroll = true;
            _list.Paint += delegate (object s, PaintEventArgs e)
            {
                if (_rows != null && _rows.Count > 0)
                {
                    DrawHeadRow(e.Graphics, _list.ClientSize.Width);
                    return;
                }
                string msg = string.IsNullOrEmpty(_emptyText) ? EmptyHint : _emptyText;
                int hintTop = Math.Max(Theme.S(20), (_list.ClientSize.Height - Theme.S(60)) / 2 - Theme.S(8));
                Ui.Text(e.Graphics, msg, new Rectangle(Theme.S(16), hintTop, _list.ClientSize.Width - Theme.S(32), Theme.S(60)),
                    Theme.TextMute, UiRole.Small,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
            };
            Controls.Add(_list);

            Resize += delegate { DoLayout(); };
            VisibleChanged += delegate { if (Visible) RefreshAll(); };
        }

        string BuildStatusLine()
        {
            DateTime? upd = HostsManager.LastUpdated();
            string s = upd.HasValue
                ? "上次更新 " + upd.Value.ToString("MM-dd HH:mm") + " · 每 " + MainForm.REFRESH_MINUTES + " 分钟更换"
                : "尚未写入";
            try
            {
                int poolCount = IpPool.DomainCount(IpPool.DefaultMaxAgeHours);
                double poolOldest = IpPool.OldestAgeHours();
                if (poolCount > 0)
                    s += " · 池 " + poolCount + "/" + HostsManager.WebDomains.Length +
                         (poolOldest > 0 ? "（最老 " + (int)poolOldest + "h）" : "");
            }
            catch { }
            return s;
        }

        string BuildSummaryLine()
        {
            if (_rows.Count == 0) return "";
            int alive = 0;
            List<int> vals = new List<int>();
            foreach (IpRow r in _rows)
            {
                if (r.Pending) continue;
                if (r.Alive && r.LatencyMs >= 0) { alive++; vals.Add(r.LatencyMs); }
            }
            if (vals.Count == 0) return _rows.Count + " 个域名 · 尚无可用延迟数据";
            vals.Sort();
            int median = vals[vals.Count / 2];
            return _rows.Count + " 个域名 · 可达 " + alive + " · 中位 " + median + " ms · 最慢 " + vals[vals.Count - 1] + " ms";
        }
    }
}
