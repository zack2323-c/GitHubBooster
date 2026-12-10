using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// IP 优选：hosts 里生效的域名 + 实测 TCP 443 握手延迟。
    /// 用表格而不是卡片堆叠：域名 / IP / 延迟条 / 数值四列，行间只有 1px 分隔线，
    /// 延迟条共用 0–800ms 的轴，横向长短直接可比。
    /// </summary>
    public sealed partial class PageIp : PageBase
    {
        readonly MainForm _main;
        Panel _head;
        Panel _list;
        FlatButton _btnRefresh;
        FlatButton _btnEditHosts;
        FlatButton _btnResetHosts;
        internal const int MaxMs = 800;
        const string EmptyHint = "hosts 中没有本程序写入的条目\r\n在「网页加速」选择 IP 直连后，会自动测速并写入";
        string _emptyText;
        readonly List<IpRow> _rows = new List<IpRow>();
        List<HostsManager.Entry> _entries = new List<HostsManager.Entry>();
        bool _measuring;



        // ---------------------------------------------------------------- 顶部卡片

        void PaintHead(Graphics g, int w)
        {
            Theme.CardBox(g, new Rectangle(0, 0, w, _head.Height), Theme.S(10));

            bool on = HostsManager.IsApplied() || _main.Settings.AutoHosts;
            string title = "自动 IP 优选";
            Ui.Text(g, title, new Rectangle(Theme.S(Theme.CardPad), Theme.S(16), Theme.S(200), Theme.S(26)), Theme.Text, UiRole.H2);
            int tw = Ui.Measure(title, UiRole.H2);
            string pillText = on ? "已开启" : "已关闭";
            int pillW = Ui.Measure(pillText, UiRole.Caption) + Theme.S(40);
            Ui.Pill(g, new Rectangle(Theme.S(Theme.CardPad) + tw + Theme.S(12), Theme.S(19), pillW, Theme.S(20)),
                pillText, on ? Theme.Ok : Theme.TextMute);

            // 两行元数据：更新时间 / 池覆盖 / 可达情况（全部是实测值）
            string line1 = BuildStatusLine();
            Ui.Text(g, line1, new Rectangle(Theme.S(Theme.CardPad), Theme.S(52), w - Theme.S(Theme.CardPad * 2), Theme.S(18)),
                Theme.TextMute, UiRole.MonoSmall);

            string line2 = BuildSummaryLine();
            if (!string.IsNullOrEmpty(line2))
                Ui.Text(g, line2, new Rectangle(Theme.S(Theme.CardPad), Theme.S(70), w - Theme.S(Theme.CardPad * 2), Theme.S(18)),
                    Theme.TextDim, UiRole.MonoSmall);
        }


        /// <summary>数据对比：中位延迟 + 可达数，直接给结论，不写形容词。</summary>

        void DrawHeadRow(Graphics g, int w)
        {
            Rectangle dom, ip, lat, val;
            IpRow.Columns(w, out dom, out ip, out lat, out val);
            int y = 0;
            Ui.Text(g, "域名", new Rectangle(dom.X, y, dom.Width, Theme.S(28)), Theme.TextMute, UiRole.Caption);
            Ui.Text(g, "IP", new Rectangle(ip.X, y, ip.Width, Theme.S(28)), Theme.TextMute, UiRole.Caption);
            Ui.Text(g, "延迟 0–" + MaxMs + " ms", new Rectangle(lat.X, y, lat.Width + val.Width + Theme.S(8), Theme.S(28)),
                Theme.TextMute, UiRole.Caption);
            Theme.Hair(g, Theme.S(12), Theme.S(28), w - Theme.S(12));
        }

        void DoLayout()
        {
            if (_head == null) return;
            int cw = Math.Max(Theme.S(320), Width - Theme.S(Theme.Gutter * 2));
            _head.Bounds = new Rectangle(Theme.S(Theme.Gutter), Theme.S(ContentTop), cw, Theme.S(96));

            int pad = Theme.S(Theme.CardPad);
            int y = Theme.S(14);
            int h = Theme.S(28);
            _btnRefresh.Width = Theme.S(88); _btnRefresh.Height = h;
            _btnRefresh.Location = new Point(cw - pad - _btnRefresh.Width, y);
            _btnEditHosts.Width = Theme.S(100); _btnEditHosts.Height = h;
            _btnEditHosts.Location = new Point(_btnRefresh.Left - Theme.S(Theme.Tight) - _btnEditHosts.Width, y);
            _btnResetHosts.Width = Theme.S(100); _btnResetHosts.Height = h;
            _btnResetHosts.Location = new Point(_btnEditHosts.Left - Theme.S(Theme.Tight) - _btnResetHosts.Width, y);

            _list.Location = new Point(Theme.S(Theme.Gutter), _head.Bottom + Theme.S(Theme.Gap));
            _list.Size = new Size(cw, Math.Max(Theme.S(120), Height - _list.Top - Theme.S(Theme.CardPad)));
            LayoutRows();
        }

        void LayoutRows()
        {
            int y = Theme.S(28);
            int w = Math.Max(Theme.S(200), _list.ClientSize.Width - Theme.S(4));
            foreach (IpRow r in _rows)
            {
                r.Left = 0; r.Top = y; r.Width = w;
                y += r.Height;
            }
            _list.AutoScrollMinSize = new Size(0, y);
        }

        void RefreshIpNow()
        {
            try
            {
                if (!_main.Settings.AutoHosts)
                {
                    IpPicker.ClearAll();
                    IpPool.Clear();
                    _main.RefreshPoolNowIfProxy();
                    HttpEngine.Reset();
                    FlushDns();
                    _main.Toast("已清空线路缓存和 DNS，新连接会重新选 IP（hosts 优选未开启）");
                    RefreshAll(true);
                    return;
                }

                IpPicker.ClearAll();
                IpPool.Clear();
                HttpEngine.Reset();
                Task.Run(delegate { FlushDns(); });
                _writing = true;
                _preview = null;
                RefreshAll();
                _main.SetAutoHosts(true, delegate
                {
                    try
                    {
                        _writing = false;
                        if (HostsManager.IsApplied()) _preview = null;
                        RefreshAll();
                    }
                    catch { }
                }, true);
            }
            catch (Exception ex) { Util.Log("刷新 IP 失败: " + ex.Message); }
        }

        public static void FlushDns()
        {
            DnsRepair.FlushDns();   // 统一实现：ipconfig /flushdns
        }

        bool _writing;
        List<HostsManager.Entry> _preview;

        void ShowInitialRows()
        {
            try
            {
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (HostsManager.Entry e in HostsManager.ReadEntries()) map[e.Domain] = e.Ip;

                List<HostsManager.Entry> list = new List<HostsManager.Entry>();
                foreach (string d in HostsManager.WebDomains)
                {
                    HostsManager.Entry e = new HostsManager.Entry();
                    e.Domain = d;
                    string ip;
                    if (map.TryGetValue(d, out ip)) e.Ip = ip;
                    list.Add(e);
                }
                _preview = list;
                _entries = list;
                BuildRows();
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Pending = true;
                    _rows[i].Waiting = false;
                    _rows[i].Invalidate();
                }
                _emptyText = null;
                _list.Invalidate();
            }
            catch { }
        }

        void ApplyProgress(string domain, string ip)
        {
            try
            {
                foreach (IpRow r in _rows)
                {
                    if (!string.Equals(r.Domain, domain, StringComparison.OrdinalIgnoreCase)) continue;
                    r.Ip = ip;
                    r.Pending = true;
                    r.Waiting = false;
                    r.Invalidate();
                    break;
                }
                if (_head != null) _head.Invalidate();
            }
            catch { }
        }

        void ApplyPreview(List<HostsManager.Entry> list)
        {
            try
            {
                if (list == null || list.Count == 0) return;
                _preview = list;
                _entries = list;
                BuildRows();
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Pending = true;
                    _rows[i].Waiting = false;
                    _rows[i].Invalidate();
                }
                _emptyText = null;
                _list.Invalidate();
                if (_head != null) _head.Invalidate();
            }
            catch { }
        }

        void ApplyMeasured(List<HostsManager.Entry> list)
        {
            try
            {
                if (list == null) return;
                for (int i = 0; i < _rows.Count; i++)
                {
                    foreach (HostsManager.Entry e in list)
                    {
                        if (!string.Equals(_rows[i].Domain, e.Domain, StringComparison.OrdinalIgnoreCase)) continue;
                        _rows[i].Ip = e.Ip;
                        _rows[i].Alive = e.Alive;
                        _rows[i].LatencyMs = e.LatencyMs;
                        _rows[i].Pending = false;
                        _rows[i].Invalidate();
                        break;
                    }
                }
                if (_head != null) _head.Invalidate();
            }
            catch { }
        }

        /// <summary>定时更换 / 健康检查写入成功后原地更新，不重建控件（避免闪白）。</summary>
        void UpdateRowsInPlace(List<HostsManager.Entry> list)
        {
            try
            {
                if (list == null) return;

                for (int i = _rows.Count - 1; i >= 0; i--)
                {
                    bool found = false;
                    foreach (HostsManager.Entry e in list)
                        if (string.Equals(_rows[i].Domain, e.Domain, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                    if (found) continue;
                    _list.Controls.Remove(_rows[i]);
                    _rows[i].Dispose();
                    _rows.RemoveAt(i);
                }

                foreach (HostsManager.Entry e in list)
                {
                    IpRow row = null;
                    foreach (IpRow r in _rows)
                        if (string.Equals(r.Domain, e.Domain, StringComparison.OrdinalIgnoreCase)) { row = r; break; }

                    if (row == null)
                    {
                        row = new IpRow();
                        row.Domain = e.Domain;
                        _list.Controls.Add(row);
                        _rows.Add(row);
                    }
                    row.Ip = e.Ip;
                    row.Alive = e.Alive;
                    row.LatencyMs = e.LatencyMs;
                    row.Pending = false;
                    row.Waiting = false;
                    row.Invalidate();
                }

                LayoutRows();
                _list.Invalidate();
                _emptyText = null;
                _entries = list;
                if (_head != null) _head.Invalidate();
            }
            catch (Exception ex) { Util.Log("原地更新 IP 列表失败: " + ex.Message); }
        }

        DateTime _lastMeasureStart = DateTime.MinValue;
        const int MEASURE_THROTTLE_SECONDS = 10;

        public void RefreshAll(bool forceMeasure = false)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(delegate { RefreshAll(forceMeasure); })); }
                catch (Exception ex) { Util.Log("刷新 IP 列表失败（切回 UI 线程异常）: " + ex.Message); }
                return;
            }
            bool applied = HostsManager.IsApplied();
            if (applied && _preview != null) _preview = null;

            if (_head != null) _head.Invalidate();

            // 【预览优先】有"测速结果但还没确认写入"的预览时，以它为准
            if (_preview != null && _preview.Count > 0)
            {
                _entries = _preview;
                BuildRows();
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Pending = true;
                    _rows[i].Waiting = !_writing;
                    _rows[i].Invalidate();
                }
                _emptyText = null;
                _list.Invalidate();
                return;
            }

            _entries = HostsManager.ReadEntries();
            BuildRows();

            if (_entries.Count == 0)
            {
                _emptyText = _writing
                    ? "正在测速…\r\n逐个探测候选 IP，完成后自动写入 hosts（约 5–15 秒）"
                    : EmptyHint;
                _list.Invalidate();
                _head.Invalidate();
                return;
            }
            _emptyText = null;
            _list.Invalidate();
            _head.Invalidate();
            if (!_measuring &&
                (forceMeasure || (DateTime.Now - _lastMeasureStart).TotalSeconds >= MEASURE_THROTTLE_SECONDS))
                MeasureAsync();
        }

        void BuildRows()
        {
            List<IpRow> fresh = new List<IpRow>();
            try
            {
                if (_entries != null)
                {
                    foreach (HostsManager.Entry e in _entries)
                    {
                        IpRow r = new IpRow();
                        r.Domain = e.Domain;
                        r.Ip = e.Ip;
                        r.Pending = true;
                        fresh.Add(r);
                    }
                }
                foreach (IpRow r in _rows) { _list.Controls.Remove(r); r.Dispose(); }
                _rows.Clear();
                foreach (IpRow r in fresh) { _list.Controls.Add(r); _rows.Add(r); }
                fresh.Clear();
                LayoutRows();
            }
            catch (Exception ex)
            {
                Util.Log("重建 IP 列表失败: " + ex.Message);
                foreach (IpRow r in _rows) { try { _list.Controls.Remove(r); r.Dispose(); } catch { } }
                _rows.Clear();
                foreach (IpRow r in fresh) { try { r.Dispose(); } catch { } }
                _emptyText = "IP 列表刷新失败，请点右上角「刷新 IP」重试";
                _list.Invalidate();
            }
        }

        async void MeasureAsync()
        {
            if (_measuring) return;
            _lastMeasureStart = DateTime.Now;
            _measuring = true;
            try
            {
                List<HostsManager.Entry> snapshot = new List<HostsManager.Entry>(_entries);
                try
                {
                    // 超时 5 秒：链路抖动时慢 IP 常 1~3 秒才连上，3 秒会误判不可达
                    await Task.Run(delegate { HostsManager.MeasureEntries(snapshot, 5000); });
                }
                catch { }

                if (!IsHandleCreated || IsDisposed) return;
                try
                {
                    if (InvokeRequired) { BeginInvoke(new Action(delegate { ApplyMeasureResult(snapshot); })); return; }
                }
                catch { }
                ApplyMeasureResult(snapshot);
            }
            finally
            {
                _measuring = false;
            }
        }

        void ApplyMeasureResult(List<HostsManager.Entry> snapshot)
        {
            try
            {
                if (snapshot == null) return;
                for (int i = 0; i < _rows.Count && i < snapshot.Count; i++)
                {
                    _rows[i].Ip = snapshot[i].Ip;
                    _rows[i].Alive = snapshot[i].Alive;
                    _rows[i].LatencyMs = snapshot[i].LatencyMs;
                    _rows[i].Pending = false;
                    _rows[i].Waiting = false;
                    _rows[i].Invalidate();
                }
                if (_head != null) _head.Invalidate();
            }
            catch { }
        }
    }
}
