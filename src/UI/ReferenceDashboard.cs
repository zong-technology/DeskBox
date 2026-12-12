using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DeskBox.Engineering;

namespace DeskBox.UI
{
    public partial class ReferenceWorkspace
    {
        private Control BuildDesktopPage()
        {
            var page = Page("智能桌面", "浏览真实文件及目录，启动常用工程软件");
            var toolbar = Toolbar();
            toolbar.AutoScroll = false;
            toolbar.WrapContents = true;
            toolbar.AutoSize = true;
            toolbar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            AddEngineeringLaunchers(toolbar);
            SetPageActions(page, Button("工程驾驶舱", () => Navigate("home")));
            var view = _legacyFactory("desktop");
            if (view != null) AddMain(page, view, toolbar);
            return page;
        }
        private Control BuildHistoryPage()
        {
            return BuildBusinessPage("history","工作记录","按时间、操作类型和级别检索真实记录 · 查看详情并导出 CSV");
        }
    }
}
