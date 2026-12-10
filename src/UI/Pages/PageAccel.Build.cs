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
    public sealed partial class PageAccel
    {
        public PageAccel(MainForm main)
        {
            _webEffects = new PageAccelWebEffects(this);
            _main = main;
            Title = "网页加速";
            Subtitle = "本地代理 127.0.0.1:" + main.Settings.ProxyPort + " · 只接管 6 个 GitHub 域名 · 关闭即还原";

            _card = new Panel();
            _card.BackColor = Theme.Card;
            _card.Paint += delegate (object s, PaintEventArgs e) { PaintCard(e.Graphics, _card.Width); };
            Controls.Add(_card);

            // ---- 主开关 ----
            _sw = new Toggle();
            _sw.Changed += delegate { ToggleProxy(_sw.On); };
            _card.Controls.Add(_sw);

            _lblState = new Label();
            _lblState.Text = "未开启";
            _lblState.Font = Theme.F(13f, FontStyle.Bold);
            _lblState.ForeColor = Theme.Text;
            _lblState.AutoSize = false;
            _lblState.TextAlign = ContentAlignment.MiddleLeft;
            _lblState.BackColor = Theme.Card;
            _card.Controls.Add(_lblState);

            _lblInfo = new Label();
            _lblInfo.Text = "代理未运行";
            _lblInfo.Font = Theme.F(8.75f);
            _lblInfo.ForeColor = Theme.TextMute;
            _lblInfo.AutoSize = false;
            _lblInfo.TextAlign = ContentAlignment.MiddleLeft;
            _lblInfo.BackColor = Theme.Card;
            _card.Controls.Add(_lblInfo);

            _btnTestPage = new FlatButton();
            _btnTestPage.Text = "连通性检测";
            _btnTestPage.Width = Theme.S(104);
            _btnTestPage.Height = Theme.S(36);
            _btnTestPage.Click += delegate { TestConnectivity(); };
            _card.Controls.Add(_btnTestPage);

            // ---- 全局加速（环境变量）----
            _swEnv = new Toggle();
            _swEnv.Changed += delegate { ToggleEnvProxy(_swEnv.On); };
            _card.Controls.Add(_swEnv);

            Label lblEnv = new Label();
            lblEnv.Text = "全局加速";
            lblEnv.Font = Theme.F(10f);
            lblEnv.ForeColor = Theme.Text;
            lblEnv.AutoSize = false;
            lblEnv.TextAlign = ContentAlignment.MiddleLeft;
            lblEnv.BackColor = Theme.Card;
            _card.Controls.Add(lblEnv);

            Label lblEnvHint = new Label();
            lblEnvHint.Text = "写入 HTTP_PROXY / HTTPS_PROXY 用户环境变量，重启终端与 VS Code 后生效";
            lblEnvHint.Font = Theme.F(8.75f);
            lblEnvHint.ForeColor = Theme.TextMute;
            lblEnvHint.AutoSize = false;
            lblEnvHint.TextAlign = ContentAlignment.MiddleLeft;
            lblEnvHint.BackColor = Theme.Card;
            _card.Controls.Add(lblEnvHint);
            _lblEnvHint = lblEnvHint;
            _lblEnv = lblEnv;

            // ---- 加速方式 ----
            Label lblMode = new Label();
            lblMode.Text = "加速方式";
            lblMode.Font = Theme.F(9.5f);
            lblMode.ForeColor = Theme.TextMute;
            lblMode.AutoSize = false;
            lblMode.TextAlign = ContentAlignment.MiddleLeft;
            lblMode.BackColor = Theme.Card;
            _card.Controls.Add(lblMode);
            _lblMode = lblMode;

            _seg = new Segmented();
            _seg.SetItems("IP 直连", "系统代理");
            _seg.Changed += delegate { SetWebExit(_seg.Selected == 0 ? 0 : 1); };
            _card.Controls.Add(_seg);

            _lblLineHint = new Label();
            _lblLineHint.Text = "";
            _lblLineHint.Font = Theme.F(8.75f);
            _lblLineHint.ForeColor = Theme.TextMute;
            _lblLineHint.AutoSize = false;
            _lblLineHint.TextAlign = ContentAlignment.MiddleLeft;
            _lblLineHint.BackColor = Theme.Card;
            _card.Controls.Add(_lblLineHint);

            RefreshWebModeButtons();

            // ---- 环境自检 ----
            _issue = new Panel();
            _issue.BackColor = Theme.Card;
            _issue.Cursor = Cursors.Hand;
            _issue.Visible = false;
            _issue.Click += delegate { FixEnvIssues(); };
            _issue.Paint += delegate (object s, PaintEventArgs e)
            {
                int box = Theme.S(14);
                Icons.Draw(e.Graphics, Icons.Kind.Alert, new Rectangle(0, (_issue.Height - box) / 2, box, box), Theme.Warn, Theme.SF(1.4f));
            };
            _card.Controls.Add(_issue);

            _lblIssueText = new Label();
            _lblIssueText.AutoSize = false;
            _lblIssueText.Font = Theme.F(8.75f);
            _lblIssueText.ForeColor = Theme.Warn;
            _lblIssueText.TextAlign = ContentAlignment.MiddleLeft;
            _lblIssueText.BackColor = Theme.Card;
            _lblIssueText.Cursor = Cursors.Hand;
            _lblIssueText.Click += delegate { FixEnvIssues(); };
            _issue.Controls.Add(_lblIssueText);

            Resize += delegate { DoLayout(); };
            DoLayout();

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = 800;
            _timer.Tick += delegate { UpdateState(); };
            _timer.Start();
        }
    }
}
