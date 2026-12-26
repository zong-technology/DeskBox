using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.Ai;
using DeskBox.Domain;

namespace DeskBox.UI
{
    internal sealed class AgentTasksForm : Form
    {
        private readonly ChatService chat;
        private readonly ListBox runs;
        private readonly TextBox details;
        private readonly Label status;
        private readonly Button refresh, stop;
        private bool loading, updating;
        private readonly string openedProject, openedEnvironment;

        internal AgentTasksForm(ChatService chat)
        {
            this.chat = chat;
            openedProject = ProjectId;
            openedEnvironment = AiEnvironment.Mode;
            Name = "agent-tasks-dialog";
            Text = "Agent 执行记录";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(780, 500);
            MinimumSize = new Size(480, 340);
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
            refresh = new Button { Text = "刷新", AutoSize = true, Name = "agent-tasks-refresh" };
            stop = new Button { Name = "agent-tasks-stop", Text = "停止所选任务", AutoSize = true, Enabled = false };
            refresh.Click += delegate { Reload(); };
            stop.Click += delegate
            {
                var item = runs.SelectedItem as AgentTask;
                if (!chat.TryCancelAgentTask(item)) UpdateCurrentRun();
            };
            toolbar.Controls.AddRange(new Control[] { refresh, stop });
            status = new Label { Name = "agent-tasks-status", Dock = DockStyle.Top, AutoSize = true,
                AccessibleRole = AccessibleRole.StatusBar, Padding = new Padding(4), UseMnemonic = false };
            ClientSizeChanged += delegate { status.MaximumSize = new Size(ClientSize.Width, 0); };
            status.MaximumSize = new Size(ClientSize.Width, 0);
            runs = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, Name = "agent-tasks-list", HorizontalScrollbar = true };
            runs.Format += delegate(object sender, ListControlConvertEventArgs args)
            {
                var item = (AgentTask)args.ListItem;
                args.Value = When(item.StartedAt) + " · " + AgentTaskText.Summary(item, IsStopping(item)) + " · " + (item.Mode == "local" ? "本地" : item.Model);
            };
            runs.FormattingEnabled = true;
            runs.SelectedIndexChanged += delegate { ShowRecord(); };
            details = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
                WordWrap = true, AccessibleName = "所选任务的完整步骤和回执", Name = "agent-task-receipt" };
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            split.Panel1.Controls.Add(runs);
            split.Panel2.Controls.Add(details);
            Controls.Add(split);
            Controls.Add(status);
            Controls.Add(toolbar);
            Shown += delegate
            {
                split.SplitterDistance = Math.Max(split.Panel1MinSize, split.Height / 3);
                chat.Changed += CloseOnScopeChange;
                chat.AgentTaskChanged += OnTaskChanged;
                AiEnvironment.Changed += CloseOnScopeChange;
                Reload();
            };
            FormClosed += delegate
            {
                chat.Changed -= CloseOnScopeChange;
                chat.AgentTaskChanged -= OnTaskChanged;
                AiEnvironment.Changed -= CloseOnScopeChange;
            };
        }

        private string ProjectId { get { var project = chat.Project; return project == null ? "" : project.Id; } }

        private void CloseOnScopeChange()
        {
            if (openedProject == ProjectId && openedEnvironment == AiEnvironment.Mode) return;
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(new Action(Close)); }
            catch (InvalidOperationException ex) { AppLog.Write("warn", "silent", "AgentTasksForm.cs " + ex.Message); }
        }

        private bool IsStopping(AgentTask item)
        {
            return item.Id == chat.ActiveTaskId && chat.CancellationPending;
        }

        private void OnTaskChanged()
        {
            if (!IsHandleCreated || IsDisposed) return;
            if (!InvokeRequired) { UpdateCurrentRun(); return; }
            try { BeginInvoke(new Action(UpdateCurrentRun)); }
            catch (InvalidOperationException ex) { AppLog.Write("warn", "silent", "AgentTasksForm.cs " + ex.Message); }
        }

        private void UpdateCurrentRun()
        {
            if (IsDisposed || loading || ProjectId != openedProject || AiEnvironment.Mode != openedEnvironment) return;
            var current = chat.LatestProjectTask;
            if (current == null) { Reload(); return; }
            var selected = runs.SelectedItem as AgentTask;
            int index = runs.Items.Cast<AgentTask>().ToList().FindIndex(task => task.Id == current.Id);
            int firstVisible = runs.TopIndex;
            updating = true;
            runs.BeginUpdate();
            try
            {
                // A pending cancellation changes the formatted row without changing the stored task.
                if (index >= 0) runs.Items.RemoveAt(index);
                runs.Items.Insert(Math.Max(0, index), current);
                SelectRun(selected == null ? current.Id : selected.Id);
                if (firstVisible >= 0 && selected != null) runs.TopIndex = firstVisible + (index < 0 ? 1 : 0);
            }
            finally { runs.EndUpdate(); updating = false; }
            ShowRecord();
        }

        private void SelectRun(string id)
        {
            int index = runs.Items.Cast<AgentTask>().ToList().FindIndex(task => task.Id == id);
            if (runs.Items.Count != 0) runs.SelectedIndex = Math.Max(0, index);
        }

        private async void Reload()
        {
            if (loading) return;
            loading = true;
            refresh.Enabled = stop.Enabled = false;
            status.Text = "正在读取当前项目和 AI 环境的执行记录…";
            try
            {
                var items = await Task.Run(() => chat.ListAgentTasks(openedProject, openedEnvironment));
                if (IsDisposed || ProjectId != openedProject || AiEnvironment.Mode != openedEnvironment) return;
                var selected = runs.SelectedItem as AgentTask;
                var current = chat.LatestProjectTask;
                // A new snapshot may have arrived while the history was being read.
                if (current != null)
                {
                    int index = items.FindIndex(item => item.Id == current.Id);
                    if (index >= 0) items[index] = current;
                    else if (chat.ActiveTaskId == current.Id) items.Insert(0, current);
                }
                runs.BeginUpdate();
                try
                {
                    runs.Items.Clear();
                    runs.Items.AddRange(items.Cast<object>().ToArray());
                    SelectRun(selected == null ? chat.ActiveTaskId : selected.Id);
                }
                finally { runs.EndUpdate(); }
                loading = false;
                ShowRecord();
            }
            catch (Exception error)
            {
                if (IsDisposed) return;
                runs.Items.Clear();
                details.Clear();
                status.Text = "无法读取执行记录 · " + error.Message;
            }
            finally
            {
                loading = false;
                if (!IsDisposed) refresh.Enabled = true;
            }
        }

        private void ShowRecord()
        {
            if (loading || updating) return;
            var item = runs.SelectedItem as AgentTask;
            status.Text = runs.Items.Count == 0 ? "当前范围没有执行记录。" : runs.Items.Count + " 条执行记录";
            if (item == null || item.ProjectId != ProjectId || item.Environment != AiEnvironment.Mode)
            {
                details.Clear();
                stop.Enabled = false;
                return;
            }
            stop.Enabled = chat.CanCancelAgentTask(item);
            string summary = AgentTaskText.Summary(item, IsStopping(item));
            var header = new[] { "任务 " + item.Id, "会话 " + item.SessionId,
                "状态 " + summary + (string.IsNullOrEmpty(item.ErrorKind) ? "" : " · " + item.ErrorKind),
                item.Mode == "model" ? "模型 " + item.Model : item.RoutingReason, "" };
            string text = string.Join("\r\n", header.Concat(item.Steps.Select(step => AgentTaskText.Step(step, true))));
            if (details.Text != text) details.Text = text;
        }

        private static string When(long value) { return DateTimeOffset.FromUnixTimeMilliseconds(value).ToLocalTime().ToString("MM-dd HH:mm:ss"); }
    }
}
