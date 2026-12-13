using System;
using System.Collections.Generic;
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
    public class CommandItem
    {
        public string Icon = "⌁";
        public string Name = "";
        public string Hint = "";
        public Action Execute;
        internal bool IsFallback;
    }

    /// <summary>Ctrl+K 全局命令面板，保留功能和文件入口，支持当前项目的位号定位。</summary>
    public class CommandPaletteForm : Form
    {
        private readonly List<CommandItem> _commands;
        private readonly Palette _palette;
        private readonly Func<string, List<CommandItem>> _dynamicProvider;
        private readonly DarkInput _query;
        private readonly DarkList _list;
        private readonly TextBox _detail;
        private readonly Label _title, _hint;
        private readonly Panel _shell;
        private readonly System.Windows.Forms.Timer _scopeCheck = new System.Windows.Forms.Timer { Interval = 200 };
        private Func<ProjectContext> _current;
        private ProjectContext _scope;
        private Action<EngineeringTag> _openTag;
        private CancellationTokenSource _pending;
        private string _status = "";

        public CommandPaletteForm(IEnumerable<CommandItem> commands, Palette palette, Func<string, List<CommandItem>> dynamicProvider = null)
        {
            _commands = commands == null ? new List<CommandItem>() : commands.ToList();
            _palette = palette;
            _dynamicProvider = dynamicProvider;
            Name = "command-palette";
            Text = "全局命令";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(720, 520);
            BackColor = palette.Bg;
            Padding = new Padding(2);

            _shell = new Panel { Dock = DockStyle.Fill, BackColor = palette.CardBg };
            _shell.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Palette.DrawRounded(e.Graphics, Color.FromArgb(190, palette.Accent),
                    new Rectangle(0, 0, _shell.Width - 1, _shell.Height - 1), 14, 1.4f);
            };
            _title = new Label { Name = "command-title", Text = Text, ForeColor = palette.Accent,
                Font = UiKit.CachedFont("Microsoft YaHei UI", 12F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
            _hint = new Label { Name = "command-keys", Text = "↑↓ 选择    Enter 打开    Esc 关闭",
                ForeColor = palette.TextDim, Font = UiKit.CachedFont("Microsoft YaHei UI", 9F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleRight };
            _query = new DarkInput { Name = "command-search", Placeholder = "输入功能、文件或位号", TabIndex = 0 };
            _query.Inner.Name = "command-query";
            _query.Inner.AccessibleName = "查找功能、文件或项目位号";
            _query.ApplyPalette(palette);
            _list = new DarkList { Name = "command-results", AccessibleName = "命令结果", TabIndex = 1,
                Palette = palette, AutoFitColumns = true, ShowKeyboardFocus = true, ScaleHeaderWithFont = true };
            _list.SetColumns(new[] { "命令或对象", "说明" }, new[] { 45, 55 });
            _detail = new TextBox { Name = "command-detail", AccessibleName = "所选结果全文", TabIndex = 2,
                BackColor = palette.CardBg, ForeColor = palette.Text, Font = _list.Font, BorderStyle = BorderStyle.None,
                Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical };
            _query.Inner.TextChanged += delegate { ReloadData(); };
            _query.KeyPressed += OnQueryKey;
            _list.SelectionChanged += delegate { ShowDetail(); };
            _list.RowActivated += delegate { ExecuteSelected(); };
            _shell.Controls.AddRange(new Control[] { _title, _hint, _query, _list, _detail });
            Controls.Add(_shell);
            _shell.Resize += delegate { ArrangeControls(); };
            _scopeCheck.Tick += delegate { if (!SameProject()) Close(); };
            Shown += delegate
            {
                if (_current != null) _scopeCheck.Start();
                _query.Inner.Focus();
                ReloadData();
            };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
            CancelSearch();
            DialogResult = DialogResult.Cancel;
            Close();
            return true;
        }

        internal void EnableTagSearch(Func<ProjectContext> current, Action<EngineeringTag> openTag)
        {
            _current = current;
            _scope = current();
            _openTag = openTag;
            _query.Placeholder = "功能、文件或位号，输入 Tag 加空格只查位号";
        }

        private bool SameProject()
        {
            if (_current == null) return true;
            var active = _current();
            return _scope == null ? active == null : _scope.SameScope(active);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var area = Screen.FromControl(Owner ?? this).WorkingArea;
            ClientSize = new Size(Math.Min(Views.TiaWorkbenchStyle.Pixels(this, 720), area.Width - 24),
                Math.Min(Views.TiaWorkbenchStyle.Pixels(this, 520), area.Height - 24));
            ArrangeControls();
            CenterToParent();
        }

        private void ArrangeControls()
        {
            int pad = Math.Min(Views.TiaWorkbenchStyle.Pixels(this, 14), Math.Max(6, _shell.ClientSize.Height / 30));
            int gap = pad / 2;
            int width = Math.Max(1, _shell.ClientSize.Width - pad * 2);
            int titleWidth = _title.PreferredWidth + gap;
            int line = Math.Max(_title.PreferredHeight, _hint.PreferredHeight);
            bool split = width < titleWidth + _hint.PreferredWidth;
            _title.SetBounds(pad, pad, titleWidth, line);
            _hint.SetBounds(split ? pad : pad + titleWidth, split ? pad + line : pad,
                split ? width : width - titleWidth, split ? _hint.PreferredHeight : line);
            _query.SetBounds(pad, _hint.Bottom + gap, width, _query.Inner.PreferredHeight + gap * 2);
            _list.StackFirstTwoCells = width < Views.TiaWorkbenchStyle.Pixels(this, 520);
            _list.ShowHeader = !_list.StackFirstTwoCells;
            _list.RowHeight = (_list.StackFirstTwoCells ? 2 : 1) * _list.Font.Height + pad;
            int top = _query.Bottom + gap;
            int free = _shell.ClientSize.Height - pad - top - gap;
            // Keep the search box fixed. Give space below the last result to its full text.
            int rows = Math.Max(1, (free - _list.HeaderHeight - _detail.Font.Height * 3 - 6) / _list.RowHeight);
            rows = Math.Min(rows, Math.Max(2, _list.RowCount));
            _list.SetBounds(pad, top, width, _list.HeaderHeight + rows * _list.RowHeight);
            _detail.SetBounds(pad, _list.Bottom + gap, width, Math.Max(1, free - _list.Height));
            if (_list.SelectedIndex >= 0) _list.SelectIndex(_list.SelectedIndex);
            else if (_list.RowCount == 0) ShowDetail();
        }

        private static bool TagPrefix(string query, out string keyword)
        {
            int split = query.IndexOfAny(new[] { ' ', '\t', ':', '：' });
            keyword = query;
            if (split < 0) return false;
            var prefix = query.Substring(0, split);
            if (!prefix.Equals("Tag", StringComparison.OrdinalIgnoreCase) && prefix != "位号") return false;
            keyword = query.Substring(split + 1).Trim();
            return true;
        }

        private async void ReloadData()
        {
            CancelSearch();
            if (!SameProject()) { Close(); return; }
            string q = (_query.Text ?? "").Trim();
            string keyword = q;
            bool tagOnly = _openTag != null && TagPrefix(q, out keyword);
            var matches = new List<CommandItem>();
            string note = "";
            if (!tagOnly)
            {
                matches.AddRange(_commands.Where(x => q.Length == 0 ||
                    (x.Name + " " + x.Hint).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0));
                if (q.Length > 0 && _dynamicProvider != null)
                {
                    try
                    {
                        foreach (var item in _dynamicProvider(q) ?? new List<CommandItem>())
                            if (!matches.Any(x => x.Name == item.Name && x.Hint == item.Hint)) matches.Add(item);
                    }
                    catch (Exception error) { note = "快捷搜索失败 · " + error.Message; }
                }
            }
            if (_scope == null || keyword.Length < (tagOnly ? 1 : 2))
            {
                if (tagOnly) note = _scope == null ? "请先选择工程项目。" : "请输入需要查找的位号。";
                ShowResults(matches, note, null);
                return;
            }

            // Do not let a quick Enter turn a pending name lookup into an AI prompt.
            var fallback = matches.Where(item => item.IsFallback).ToList();
            matches.RemoveAll(item => item.IsFallback);
            ShowResults(matches, "正在查找当前项目位号…", null);
            var operation = new CancellationTokenSource();
            _pending = operation;
            var token = operation.Token;
            try
            {
                await Task.Delay(180, token);
                var page = await Task.Run(() => new TagCenter().SearchNames(_scope, keyword, 20, token), token);
                if (token.IsCancellationRequested || IsDisposed || !SameProject()) return;
                foreach (var item in page.Items)
                {
                    var tag = item;
                    matches.Add(new CommandItem { Icon = "▤", Name = "Tag · " + tag.TagName,
                        Hint = "系统 " + tag.SystemId + " · 版本 " + tag.Revision + " · TagId " + tag.TagId,
                        Execute = () => _openTag(tag) });
                }
                if (tagOnly || page.Total != 0 || page.Recovered)
                {
                    var count = page.Total == 0 ? "未找到匹配位号" : "位号 " + page.Total +
                        (page.Total > page.Items.Count ? " · 仅显示前 " + page.Items.Count + " 条，请细化搜索" : "");
                    note = (page.Recovered ? "主台账损坏，已读取备份 · " : "") + count + " · 项目 " + _scope.Name +
                        (note.Length == 0 ? "" : "\r\n" + note);
                }
                matches.AddRange(fallback);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) { note = "位号搜索失败 · " + error.Message; }
            finally
            {
                if (_pending == operation) _pending = null;
                operation.Dispose();
            }
            if (!token.IsCancellationRequested && !IsDisposed && SameProject())
                ShowResults(matches, note, SelectedCommand);
        }

        private CommandItem SelectedCommand
        {
            get { return _list.SelectedRow == null ? null : _list.SelectedRow.Tag as CommandItem; }
        }

        private void ShowResults(List<CommandItem> matches, string note, CommandItem preserve)
        {
            _status = note;
            _list.SetRows(matches.Select(x => new ListRow { Cells = new[] { x.Icon + "  " + x.Name, x.Hint }, Tag = x,
                Accent = x.Name.Contains("AI&SI") || x.Name.Contains("工程工具") ? _palette.Accent : (Color?)null }).ToList());
            ArrangeControls();
            if (_list.RowCount > 0) _list.SelectIndex(Math.Max(0, matches.IndexOf(preserve)));
        }

        private void ShowDetail()
        {
            var item = SelectedCommand;
            string text = item == null ? "" : item.Name + "\r\n" + item.Hint;
            if (_status.Length > 0) text = _status + (text.Length == 0 ? "" : "\r\n" + text);
            _detail.Text = text;
            if (!_detail.IsHandleCreated || text.Length == 0) return;
            _detail.Select(0, 0);
            _detail.ScrollToCaret();
            int next = _detail.GetFirstCharIndexFromLine(1);
            int line = next < 0 ? 0 : _detail.GetPositionFromCharIndex(next).Y - _detail.GetPositionFromCharIndex(0).Y;
            if (line <= 0) line = _detail.Font.Height;
            int available = _shell.ClientSize.Height - _detail.Top - _detail.Left;
            int visible = Math.Max(1, available / line);
            _detail.Height = visible * line;
            _detail.ScrollBars = _detail.GetLineFromCharIndex(text.Length - 1) < visible ? ScrollBars.None : ScrollBars.Vertical;
        }

        private void OnQueryKey(object sender, KeyEventArgs e)
        {
            int index = _list.SelectedIndex;
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ExecuteSelected(); return; }
            if (e.KeyCode != Keys.Down && e.KeyCode != Keys.Up) return;
            e.SuppressKeyPress = true;
            if (_list.RowCount > 0)
                _list.SelectIndex(Math.Min(_list.RowCount - 1, Math.Max(0, index + (e.KeyCode == Keys.Down ? 1 : -1))));
        }

        private void ExecuteSelected()
        {
            if (!SameProject()) { Close(); return; }
            var command = SelectedCommand;
            if (command == null || command.Execute == null) return;
            var owner = Owner;
            CancelSearch();
            Close();
            try { command.Execute(); }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, "命令执行失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CancelSearch()
        {
            var pending = _pending;
            _pending = null;
            if (pending != null) pending.Cancel();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _scopeCheck.Stop();
            CancelSearch();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CancelSearch();
                _scopeCheck.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
