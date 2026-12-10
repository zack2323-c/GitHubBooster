using System;
using System.Drawing;
using System.Windows.Forms;

namespace GhBooster
{
    /// <summary>
    /// 无滚动条滚动：把滚轮消息转发给指定控件的滚动实现。
    /// PageDownload（任务列表）与 PageSettings（设置内容）以前各写一份 IMessageFilter，
    /// 连 0x020A / delta * S(56)/120 都一样，这里统一。
    /// </summary>
    internal sealed class WheelScrollFilter : IMessageFilter
    {
        readonly Control _page;
        readonly Control _target;
        readonly Func<bool> _canScroll;
        readonly Func<int, bool> _scroll;

        public WheelScrollFilter(Control page, Control target, Func<bool> canScroll, Func<int, bool> scroll)
        {
            _page = page;
            _target = target;
            _canScroll = canScroll;
            _scroll = scroll;
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) return false;                       // WM_MOUSEWHEEL
            if (_page == null || !_page.Visible || !_page.IsHandleCreated) return false;
            if (_target == null || !_target.Visible) return false;
            if (_canScroll == null || !_canScroll()) return false;
            Point pos = Cursor.Position;
            if (!_target.RectangleToScreen(_target.ClientRectangle).Contains(pos)) return false;
            int delta = (short)((long)m.WParam >> 16);
            return _scroll != null && _scroll(-(delta * Theme.S(56) / 120));
        }
    }
}
