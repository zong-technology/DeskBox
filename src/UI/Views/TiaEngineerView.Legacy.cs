using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.Ai;
using DeskBox.AppServices;

namespace DeskBox.UI.Views
{
    public sealed partial class TiaEngineerView
    {
        private void OpenLegacyRecords()
        {
            var records = new TiaLegacyRecords(projects);
            if (projectScope == null ? records.Project != null : !projectScope.SameScope(records.Project))
                throw new InvalidOperationException("项目已变化，请重新打开 PLC Studio。");
            using (var dialog = ReviewWindow("旧版记录 · 只读核对", 890, 650))
            using (var cancel = new CancellationTokenSource())
            {
                var token = cancel.Token;
                dialog.Name = "tia-legacy-dialog";
                dialog.Padding = new Padding(TiaWorkbenchStyle.Pixels(this, 12));
                dialog.MinimumSize = new Size(Math.Min(dialog.Width, TiaWorkbenchStyle.Pixels(this, 410)),
                    Math.Min(dialog.Height, TiaWorkbenchStyle.Pixels(this, 370)));
                bool global = projectScope == null;
                var note = Caption(global
                    ? "全局工具 · 显示当前 AI 环境的旧版与全局记录，以及共用的作业回执。只读查看，不会恢复或执行作业。"
                    : "仅列出来源在本项目内的旧记录。无归属的需求与资料，请切换到「未绑定工程 · 全局工具」查看。");
                note.Name = "tia-legacy-hint";
                note.Padding = new Padding(0, 0, 0, TiaWorkbenchStyle.Pixels(this, 8));
                UiKit.FitWrappedLabel(note);
                var list = new ListBox { Name = "tia-legacy-list", AccessibleName = "旧版记录，按修改时间倒序",
                    Dock = DockStyle.Top, BorderStyle = BorderStyle.None, BackColor = Palette.PanelAlt, ForeColor = Palette.Text,
                    HorizontalScrollbar = true, IntegralHeight = false, TabIndex = 0 };
                var detail = TextArea("来源、文件校验与只读内容");
                detail.Name = "tia-legacy-detail";
                detail.MaxLength = int.MaxValue;
                detail.WordWrap = true;
                detail.ScrollBars = RichTextBoxScrollBars.Vertical;
                detail.BackColor = Palette.CardBg;
                detail.ForeColor = Palette.Text;
                detail.TabIndex = 1;
                var actions = Bar();
                actions.Dock = DockStyle.Bottom;
                actions.TabIndex = 2;
                Func<bool, Task> load = null;
                var open = Button("确认归属并只读查看", async () => await load(false), false);
                open.Name = "tia-legacy-open";
                open.Primary = true;
                open.Enabled = false;
                var refresh = Button("刷新", async () => await load(true), false);
                refresh.Name = "tia-legacy-refresh";
                var close = Button("关闭", dialog.Close, false);
                close.Name = "tia-legacy-close";
                actions.Controls.AddRange(new Control[] { open, refresh, close });
                var body = new Panel { Dock = DockStyle.Fill, TabIndex = 0 };
                body.Controls.AddRange(new Control[] { detail, list });
                body.Resize += delegate
                {
                    int line = Math.Max(1, list.ItemHeight);
                    list.Height = line * Math.Min(6, Math.Max(2, body.ClientSize.Height / (line * 3)));
                };
                dialog.Controls.AddRange(new Control[] { body, note, actions });
                dialog.KeyPreview = true;
                dialog.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; dialog.Close(); }
                };

                var items = new TiaLegacyRecord[0];
                Action<TiaLegacyRecord> select = item =>
                {
                    open.Enabled = item != null && !item.Blocked;
                    open.Text = open.AccessibleName = global || item != null && item.ConfirmedUtc != null
                        ? "只读查看" : "确认归属并只读查看";
                    if (item != null) detail.Text = LegacyEvidence(item, global);
                };
                list.SelectedIndexChanged += delegate
                {
                    if (list.Enabled) select(list.SelectedIndex < 0 ? null : items[list.SelectedIndex]);
                };
                load = async scan =>
                {
                    if (!records.IsCurrent) { dialog.Close(); return; }
                    int index = list.SelectedIndex;
                    if (!scan && index < 0) return;
                    list.Enabled = open.Enabled = refresh.Enabled = false;
                    detail.Text = scan ? "正在查找旧版记录…" : "正在核对原记录与来源…";
                    try
                    {
                        if (scan)
                        {
                            list.Items.Clear();
                            items = await Task.Run(() => records.Scan(token), token);
                            if (token.IsCancellationRequested || !records.IsCurrent) return;
                            list.Items.AddRange(items.Select(row => LegacyTitle(row, global)).ToArray());
                            list.Enabled = true;
                            if (items.Length != 0) list.SelectedIndex = 0;
                            else detail.Text = "没有可核对的记录。无法解析、来源不明或不在项目范围内的资料不会导入。";
                        }
                        else
                        {
                            var row = items[index];
                            bool confirm = !global && row.ConfirmedUtc == null;
                            string content = await Task.Run(() => records.Read(row, confirm, token), token);
                            if (token.IsCancellationRequested || !records.IsCurrent) return;
                            list.Items[index] = LegacyTitle(row, global);
                            select(row);
                            detail.Text = (global ? "全局记录" : "已确认归属 · " + projectScope.Name + "  " + projectScope.Id) +
                                "  ·  只读\r\n\r\n" + content + "\r\n\r\n" + detail.Text;
                            detail.Select(0, 0);
                            detail.ScrollToCaret();
                            detail.Focus();
                        }
                    }
                    catch (OperationCanceledException ex) { AppLog.Write("warn", "silent", "TiaEngineerView.Legacy.cs " + ex.Message); }
                    catch (Exception error)
                    {
                        if (!token.IsCancellationRequested)
                            detail.Text = "未能核对记录，请检查原文件与项目范围后刷新。\r\n" + error.Message;
                    }
                    finally
                    {
                        if (!token.IsCancellationRequested)
                        {
                            if (!records.IsCurrent) dialog.Close();
                            else list.Enabled = refresh.Enabled = true;
                        }
                    }
                };
                dialog.Shown += async delegate { await load(true); };
                dialog.FormClosed += delegate { cancel.Cancel(); };
                Action guard = delegate
                {
                    if (!token.IsCancellationRequested && !records.IsCurrent && dialog.IsHandleCreated)
                        dialog.BeginInvoke(new Action(dialog.Close));
                };
                projects.Changed += guard;
                AiEnvironment.Changed += guard;
                try { dialog.ShowDialog(Form.ActiveForm ?? FindForm()); }
                finally
                {
                    projects.Changed -= guard;
                    AiEnvironment.Changed -= guard;
                    cancel.Cancel();
                }
            }
        }

        private static string LegacyTitle(TiaLegacyRecord row, bool global)
        {
            var status = global ? "全局" : row.Blocked ? "校验异常" : row.ConfirmedUtc == null ? "待确认" : "已确认";
            return row.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + "    " + row.Kind + "    " + status;
        }

        private string LegacyEvidence(TiaLegacyRecord row, bool global)
        {
            string scope = global ? "全局工具" : "当前项目  " + projectScope.Name + "  " + projectScope.Id;
            string state = global ? "仅供只读查看。" : row.Blocked ? "归属记录或原文件校验异常，已停止读取。" :
                row.ConfirmedUtc == null ? "请核对来源。确认后仅保存归属与哈希，原文件保持不变。" :
                "确认时间（UTC）  " + row.ConfirmedUtc;
            return scope + "  ·  " + (AiEnvironment.Local ? "本地环境" : "网络环境") + "\r\n" + state +
                "\r\n\r\n工程来源\r\n" + (string.IsNullOrWhiteSpace(row.Sources) ? "未记录" : row.Sources) +
                (string.IsNullOrEmpty(row.Fingerprint) ? "" : "\r\n来源指纹\r\n" + row.Fingerprint) +
                "\r\n\r\n原文件\r\n" + row.Path + "\r\n原文件 SHA-256\r\n" + row.Sha256 +
                (row.RequestSha256 == null ? "" : "\r\n作业请求 SHA-256\r\n" + row.RequestSha256);
        }
    }
}
