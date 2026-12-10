using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GhBooster
{
    // P3-6：MainForm 按职责拆成多个 partial 文件，主文件控制在 800 行以内。
    public sealed partial class MainForm
    {
        void ShowPage(int index)
        {
            _pDownload.Visible = index == 0;
            _pClone.Visible = index == 1;
            _pAccel.Visible = index == 2;
            _pSettings.Visible = index == 3;
            _pAbout.Visible = index == 5;
            _pIp.Visible = index == 4;
            RefreshLineBadge();
            _navDownload.Active = index == 0;
            _navClone.Active = index == 1;
            _navAccel.Active = index == 2;
            _navSettings.Active = index == 3;
            _navIp.Active = index == 4;
            _navAbout.Active = index == 5;
            _navDownload.Invalidate(); _navClone.Invalidate(); _navAccel.Invalidate();
            _navSettings.Invalidate(); _navIp.Invalidate(); _navAbout.Invalidate();
            Panel p = index == 0 ? (Panel)_pDownload
                    : index == 1 ? (Panel)_pClone
                    : index == 2 ? (Panel)_pAccel
                    : index == 3 ? (Panel)_pSettings
                    : index == 4 ? (Panel)_pIp
                    : (Panel)_pAbout;
            p.BringToFront();
            if (index == 5) _pAbout.RefreshEnv();
            if (index == 4) _pIp.RefreshAll();
        }

        NavItem CreateNav(string text, string glyph, int index)
        {
            NavItem n = new NavItem();
            n.Text = text;
            n.IconGlyph = glyph;
            // 页面序号是 1..6，图标枚举是 0..5
            n.IconKind = index - 1;
            n.Dock = DockStyle.Top;
            n.Height = Theme.S(46);
            n.Tag = index;
            return n;
        }

    }
}
