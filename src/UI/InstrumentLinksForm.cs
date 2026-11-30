using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Engineering;

namespace DeskBox.UI
{
    internal sealed class InstrumentLinksForm : Form
    {
        private readonly ProjectContext project;
        private readonly Func<ProjectContext> active;
        private readonly InstrumentService service;
        private readonly string assetId;
        private readonly DataGridView links = InstrumentRegisterForm.Grid("instrument-link-history", "关联对象", "状态");
        private readonly DataGridView options = InstrumentRegisterForm.Grid("instrument-link-candidates", "当前项目记录", "状态");
        private readonly Label empty = new Label { Dock = DockStyle.Fill, Padding = new Padding(7), Name = "instrument-link-empty",
            Text = "没有可添加的记录。可清除筛选，或先创建来源记录。", UseMnemonic = false, Visible = false };
        private readonly TextBox filter = new TextBox { Width = 180, AccessibleName = "筛选可关联记录", Name = "instrument-link-filter" };
        private readonly TextBox detail = new TextBox { Dock = DockStyle.Fill, Height = 76, Multiline = true,
            ReadOnly = true, ScrollBars = ScrollBars.Vertical, AccessibleName = "关联详情" };
        private readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false,
            AccessibleName = "关联操作状态" };
        private readonly Button append = ActionButton("添加关联", "instrument-link-add");
        private readonly Button withdraw = ActionButton("撤回关联…", "instrument-link-withdraw");
        private readonly Button restore = ActionButton("恢复上一版…", "instrument-link-restore");
        private readonly Button stop = ActionButton("取消操作", "instrument-link-cancel");
        private readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 250 };
        private InstrumentLinks data;
        private CancellationTokenSource work;

        internal InstrumentLinksForm(ProjectContext project, Func<ProjectContext> active, InstrumentService service, InstrumentAsset asset)
        {
            this.project = project;
            this.active = active;
            this.service = service;
            assetId = asset.Id;
            Name = "instrument-links";
            Text = "关联记录 · " + asset.Number + " · " + project.Name;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            MinimumSize = new Size(565, 420);
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(790, screen.Width - 35), Math.Min(540, screen.Height - 60));
            foreach (var grid in new[] { links, options })
            {
                grid.Columns[0].FillWeight = 78;
                grid.Columns[1].FillWeight = 22;
            }
            var reload = ActionButton("重新读取", "instrument-link-reload");
            var close = ActionButton("关闭", "instrument-link-close");
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;

            var existing = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            existing.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            existing.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            existing.Controls.Add(Bar(new Label { Text = "关联历史", AutoSize = true, Margin = new Padding(3, 7, 8, 3) }, withdraw, restore), 0, 0);
            existing.Controls.Add(links, 0, 1);
            var candidates = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            candidates.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            candidates.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            candidates.Controls.Add(Bar(new Label { Text = "筛选项目记录", AutoSize = true, Margin = new Padding(3, 7, 8, 3) }, filter, append), 0, 0);
            var candidateList = new Panel { Dock = DockStyle.Fill };
            candidateList.Controls.Add(options);
            candidateList.Controls.Add(empty);
            candidates.Controls.Add(candidateList, 0, 1);
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(6) };
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.Controls.Add(existing, 0, 0);
            body.Controls.Add(detail, 0, 1);
            body.Controls.Add(candidates, 0, 2);
            body.Controls.Add(status, 0, 3);
            body.Controls.Add(Bar(reload, stop, close), 0, 4);
            Controls.Add(body);

            links.SelectionChanged += delegate { ShowLink(); };
            options.SelectionChanged += delegate { UpdateActions(); };
            filter.TextChanged += delegate { ShowOptions(); };
            reload.Click += delegate { Reload(); };
            stop.Click += delegate { if (work != null) work.Cancel(); };
            append.Click += delegate
            {
                var target = Selected<InstrumentLinkTarget>(options);
                if (target != null) Mutate("关联已保存。", token => service.AddLink(project, assetId, target.Kind, target.Id, token));
            };
            withdraw.Click += delegate
            {
                var row = Selected<InstrumentLinkView>(links);
                if (row == null || MessageBox.Show(this, "确认撤回所选关联？关联历史将继续保留。", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                Mutate("关联已撤回。", token => service.WithdrawLink(project, assetId, row.Link.Id, token));
            };
            restore.Click += delegate
            {
                if (MessageBox.Show(this, "恢复当前项目的上一版仪表关联？所有仪表的关联都将回到该版本。", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                Mutate("关联已恢复。", token => service.RestoreLinks(project, token));
            };
            watch.Tick += delegate { if (!project.SameScope(active())) Close(); };
            Shown += delegate { watch.Start(); Reload(); };
            UpdateActions();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            watch.Dispose();
            if (work != null) work.Cancel();
            base.OnFormClosed(e);
        }

        private void Reload(string message = "")
        {
            Run(token => service.ReadLinks(project, assetId, token), value =>
            {
                data = value;
                links.Rows.Clear();
                foreach (var row in data.Rows.OrderByDescending(item => item.Link.RecordedAt))
                {
                    string state = row.Link.WithdrawnAt != 0 ? "已撤回" : row.Target == null ? "来源不可用" : "有效";
                    links.Rows[links.Rows.Add(row.Target == null ? row.Link.TargetId : row.Target.Label, state)].Tag = row;
                }
                ShowLink();
                ShowOptions();
                status.Text = data.Recovered ? "已读取上一版，只读。可恢复关联备份或回到台账恢复仪表。" :
                    message + " 关联历史 " + links.Rows.Count + " 项。";
            }, message);
        }

        private void Mutate(string message, Action<CancellationToken> action)
        {
            Run(token => { action(token); return true; }, saved => Reload(message));
        }

        private async void Run<T>(Func<CancellationToken, T> worker, Action<T> done, string prefix = "")
        {
            if (work != null || IsDisposed || !project.SameScope(active())) return;
            var operation = new CancellationTokenSource();
            work = operation;
            UpdateActions();
            status.Text = prefix + " 正在处理…";
            try
            {
                var result = await Task.Run(() => worker(operation.Token), operation.Token);
                if (IsDisposed || !project.SameScope(active())) return;
                work = null;
                done(result);
            }
            catch (OperationCanceledException) { if (!IsDisposed) status.Text = prefix + " 操作已取消。"; }
            catch (Exception error) { if (!IsDisposed) status.Text = prefix + " 操作失败 · " + error.Message; }
            finally
            {
                if (ReferenceEquals(work, operation)) work = null;
                if (!IsDisposed) UpdateActions();
                operation.Dispose();
            }
        }

        private void ShowOptions()
        {
            options.Rows.Clear();
            if (data == null) return;
            var current = data.Rows.Where(row => row.Link.WithdrawnAt == 0).ToLookup(row => Tuple.Create(row.Link.TargetKind, row.Link.TargetId));
            var search = filter.Text.Trim();
            foreach (var target in data.Candidates.Where(item => !current.Contains(Tuple.Create(item.Kind, item.Id))
                && (item.Label + " " + item.Id + " " + item.Source + (item.Kind == InstrumentService.IncidentTarget ? " 现场事件" : " 验证"))
                    .IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(item => item.Label, StringComparer.CurrentCultureIgnoreCase).Take(501))
            {
                if (options.Rows.Count == 500)
                {
                    options.Rows.Add("仅展示前 500 项，请缩小筛选范围。", "");
                    break;
                }
                string label = target.Kind == InstrumentService.IncidentTarget ? "现场事件 · " + target.Label : target.Label;
                options.Rows[options.Rows.Add(label, target.Status)].Tag = target;
            }
            empty.Visible = options.Rows.Count == 0;
            options.Visible = !empty.Visible;
            UpdateActions();
        }

        private void ShowLink()
        {
            var row = Selected<InstrumentLinkView>(links);
            if (row == null) detail.Text = "暂无选中的关联。可从下方当前项目记录中选择并添加。";
            else
            {
                var link = row.Link;
                detail.Text = "关联 " + link.Id + " · 来源 " + link.TargetId + " · 建立时 v" + link.TargetRevisionAtLink + "\r\n"
                    + (row.Target == null ? "来源当前不可用" : "当前 v" + row.Target.Revision + " · " + row.Target.Status + " · " + row.Target.Source)
                    + "\r\n" + FormatTime(link.RecordedAt) + " · " + link.RecordedBy
                    + (link.WithdrawnAt == 0 ? "" : "\r\n撤回 " + FormatTime(link.WithdrawnAt) + " · " + link.WithdrawnBy);
            }
            UpdateActions();
        }

        private void UpdateActions()
        {
            var row = Selected<InstrumentLinkView>(links);
            bool editable = work == null && data != null && !data.Recovered;
            append.Enabled = editable && Selected<InstrumentLinkTarget>(options) != null;
            withdraw.Enabled = editable && row != null && row.Link.WithdrawnAt == 0;
            restore.Enabled = work == null && data != null && data.LinkBackup;
            stop.Enabled = work != null;
        }

        private static T Selected<T>(DataGridView grid) where T : class
        {
            return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as T;
        }

        private static string FormatTime(long value)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(value).LocalDateTime.ToString("yyyy-MM-dd HH:mm");
        }

        private static Button ActionButton(string label, string name)
        {
            return new Button { Text = label, Name = name, AutoSize = true };
        }

        private static FlowLayoutPanel Bar(params Control[] controls)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            bar.Controls.AddRange(controls);
            return bar;
        }
    }
}
