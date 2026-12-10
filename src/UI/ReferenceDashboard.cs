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
        private Control BuildToolWorkspace()
        {
            var page=Page("工程工具工作区","仪表换算、S7地址、Modbus、联锁检查与验证模板");var toolbar=Toolbar();toolbar.Controls.Add(Button("返回工具目录",()=>Navigate("engineering"),false,145));var view=_legacyFactory("engineering") as Views.ViewBase;if(view!=null){view.ApplyPalette(_p);view.UseReferenceLayout();AddMain(page,view,toolbar);_reload["tool-workspace"]=()=>view.Activate();}return page;
        }
    }
}
