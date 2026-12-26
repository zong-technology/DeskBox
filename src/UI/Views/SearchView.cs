using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Fs;

namespace DeskBox.UI.Views
{
    /// <summary>文件搜索：条件式筛选 + 结果列表 + 预览联动。</summary>
    public class SearchView : ViewBase
    {
        private readonly FileIndex _index;
        private readonly FileLibrary _library;
        private readonly FileHistory _history;
        private DarkInput _query;
        private DarkSelect _ext, _size, _time, _sort;
        private DarkButton _btnSearch, _btnRebuild, _btnFavorite, _btnNl, _btnKnowledge;
        private DarkList _list;
        private Label _status, _knowledgeHint;
        private SearchOutcome _last;
        private string _projectRoot;
        private ProjectContext _project;
        private CancellationTokenSource _knowledgeCancellation;
        private ProjectContext _knowledgeScope;
        private string _knowledgeQuery = "", _knowledgeCursor = "";
        private int _knowledgeBatch, _knowledgeScanned;
        private System.Windows.Forms.Timer _indexTimer;
        public void SetProjectContext(ProjectContext project)
        {
            bool same = _project == null ? project == null : _project.SameScope(project);
            _project = project;
            if (_btnKnowledge != null && _knowledgeCancellation == null)
                _btnKnowledge.Enabled = _project != null;
            if (same) return;
            CancelKnowledgeSearch(false);
            ResetKnowledgeContinuation();
            UpdateKnowledgeButton();
            _query.Text = "";
            SetProjectScope(project == null ? null : project.Root, project == null ? null : project.Name);
        }

        public string FolderScope { get { return _projectRoot; } }
        public event Action<string> FolderScopeChanged;
        private DarkButton _clearProjectScope;
        public void SearchText(string text){_query.Text=text??"";DoSearch();}
        internal void SearchEntireProject(string text, ProjectContext scope)
        {
            if (text != null) _query.Text = text;
            var root = scope == null ? null : scope.Root;
            if (!string.Equals(FolderScope, root, StringComparison.OrdinalIgnoreCase))
                SetProjectScope(root, scope == null ? null : scope.Name);
            else if (text != null) DoSearch();
        }
        public void FilterType(int index){_ext.SelectedIndex=index;DoSearch();}
        private FlowLayoutPanel _referenceFilters;
        public override void UseReferenceLayout()
        {
            base.UseReferenceLayout();
            if (_referenceFilters != null) return;
            var oldToolbar = _query.Parent;
            _referenceFilters = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, BackColor = Palette.Bg };
            var toggle = new DarkButton("筛选条件") { Name = "search-filters-toggle", Palette = Palette };
            var advanced = new Control[] { _ext, _size, _time, _sort, _btnNl, _btnRebuild, _btnFavorite };
            var order = new Control[] { _query, _btnSearch, _btnKnowledge, toggle }.Concat(advanced).ToArray();
            int gap = TiaWorkbenchStyle.Pixels(this, 6);
            int toggleWidth = TextRenderer.MeasureText("收起筛选 · 4", toggle.Font).Width + gap * 3;
            foreach (var control in order)
            {
                control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                control.Margin = new Padding(0, 0, gap, gap);
                control.Height = TiaWorkbenchStyle.Pixels(this, 32);
                var button = control as DarkButton;
                if (button != null) button.Width = TextRenderer.MeasureText(button.Text, button.Font).Width + gap * 3;
                var select = control as DarkSelect;
                if (select != null)
                {
                    var font = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.Caption, FontStyle.Regular);
                    select.Width = select.Inner.Items.Cast<object>().Max(item => TextRenderer.MeasureText(item.ToString(), font).Width)
                        + TiaWorkbenchStyle.Pixels(this, 34);
                }
                _referenceFilters.Controls.Add(control);
            }
            toggle.Width = toggleWidth;
            _referenceFilters.SetFlowBreak(toggle, true);
            _referenceFilters.SetFlowBreak(_btnFavorite, true);
            _knowledgeHint.AutoEllipsis = true;
            _knowledgeHint.Height = Math.Max(_knowledgeHint.Font.Height + 4, TiaWorkbenchStyle.Pixels(this, 20));
            _referenceFilters.Controls.Add(_knowledgeHint);
            _referenceFilters.SetFlowBreak(_knowledgeHint, true);
            _status.AutoSize = true;
            _status.Margin = new Padding(0, 0, gap, gap);
            _referenceFilters.Controls.Add(_status);
            bool expanded = false;
            string defaultHint = _knowledgeHint.Text;
            Action update = delegate
            {
                foreach (var item in advanced) item.Visible = expanded;
                int active = new[] { _ext, _size, _time, _sort }.Count(select => select.SelectedIndex > 0);
                toggle.Text = (expanded ? "收起筛选" : "筛选条件") + (active > 0 ? " · " + active : "");
                _knowledgeHint.Visible = expanded || _knowledgeHint.Text != defaultHint;
            };
            toggle.Click += delegate { expanded = !expanded; update(); };
            foreach (var select in advanced.OfType<DarkSelect>()) select.SelectedIndexChanged += delegate { update(); };
            _knowledgeHint.TextChanged += delegate { update(); };
            Action arrange = delegate
            {
                int width = _referenceFilters.ClientSize.Width;
                _query.Width = Math.Max(TiaWorkbenchStyle.Pixels(this, 150),
                    width - _btnSearch.Width - _btnKnowledge.Width - toggle.Width - 4 * gap);
                _knowledgeHint.Width = Math.Max(1, width - gap * 2);
                _status.MaximumSize = new Size(Math.Max(1, width - gap), 0);
            };
            _referenceFilters.SizeChanged += delegate { arrange(); };
            _btnKnowledge.TextChanged += delegate
            {
                _btnKnowledge.Width = TextRenderer.MeasureText(_btnKnowledge.Text, _btnKnowledge.Font).Width + gap * 3;
                arrange();
            };
            update();
            Body.Controls.Add(_referenceFilters);
            oldToolbar.Dispose();
            _list.ShowKeyboardFocus = _list.ScaleHeaderWithFont = true;
            _list.BringToFront();
        }
        public void SetProjectScope(string root, string name)
        {
            if (_project != null && !_project.CanAccessPath(root))
            {
                root = _project.Root;
                name = _project.Name;
            }
            _projectRoot = string.IsNullOrWhiteSpace(root) ? null : Path.GetFullPath(root);
            if (_clearProjectScope != null) _clearProjectScope.Visible = _project == null && _projectRoot != null;
            HintLabel.Text = _projectRoot == null ? "搜索全部已索引文件" : "搜索范围：" + name + " · " + _projectRoot;
            if (FolderScopeChanged != null) FolderScopeChanged(_projectRoot);
            DoSearch();
        }
        private List<FileEntry> _current = new List<FileEntry>();

        public event Action<FileEntry> EntrySelected;
        public event Action<FileEntry> EntryActivated;
        public event Action<SearchOutcome> Searched;

        public SearchView(Store store, FileIndex index, FileLibrary library, FileHistory history)
            : base(store, "文件搜索", "支持文件名 / 类型 / 路径 / 时间 / 大小组合筛选，回车执行")
        {
            _index = index;
            _library = library;
            _history = history;
            Build();
            VisibleChanged += delegate { if (!Visible && _knowledgeCancellation != null) CancelKnowledgeSearch(false); };
            UpdateStatus();
            _indexTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            _indexTimer.Tick += delegate { UpdateStatus(); if (_index != null && !_index.IsIndexing) { _indexTimer.Stop(); DoSearch(); } };
            _indexTimer.Start();
            if (_index != null) _index.Changed += IndexChanged;
        }

        private void SafeUi(Action a)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) BeginInvoke(a); else a();
            }
            catch (Exception ex) { AppLog.Write("warn", "silent", "SearchView.cs:175 " + ex.Message); }
        }

        private void Build()
        {
            _clearProjectScope = new DarkButton("返回全局搜索") { Width = 120, Height = 28, Top = 8, Visible = false, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            _clearProjectScope.Click += delegate { SetProjectScope(null, null); };
            Header.Controls.Add(_clearProjectScope);
            Header.Resize += delegate { _clearProjectScope.Left = Math.Max(180, Header.Width - 130); };
            _clearProjectScope.Left = Math.Max(180, Header.Width - 130);
            var top = new Panel { Dock = DockStyle.Top, Height = 112, BackColor = Palette.Bg };

            _query = new DarkInput { Left = 0, Top = 2, Width = 320, Placeholder = "文件名 / 关键词，如 校准 报告" };
            _query.Palette = Palette;
            _query.Inner.TextChanged += delegate
            {
                if (string.IsNullOrEmpty(_knowledgeQuery)
                    || string.Equals((_query.Text ?? "").Trim(), _knowledgeQuery, StringComparison.Ordinal)) return;
                if (_knowledgeCancellation != null) CancelKnowledgeSearch(false);
                ResetKnowledgeContinuation();
                UpdateKnowledgeButton();
                _knowledgeHint.Text = "搜索词已更改；下一次检索将从第一批开始。";
            };
            _query.KeyPressed += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DoSearch(); } };

            _ext = new DarkSelect(new[] { "全部类型", "文档", "表格", "图片", "视频", "音频", "压缩包", "程序", "代码", "PDF" }) { Left = 330, Top = 2, Width = 110 };
            _size = new DarkSelect(new[] { "任意大小", "> 1 MB", "> 10 MB", "> 100 MB", "> 1 GB", "< 1 MB" }) { Left = 448, Top = 2, Width = 110 };
            _time = new DarkSelect(new[] { "任意时间", "今天", "最近 7 天", "最近 30 天", "今年" }) { Left = 566, Top = 2, Width = 110 };
            _sort = new DarkSelect(new[] { "按名称", "按时间↓", "按大小↓", "按路径" }) { Left = 684, Top = 2, Width = 100 };
            foreach (var c in new Control[] { _ext, _size, _time, _sort })
            {
                var d = c as DarkSelect;
                if (d != null) { d.Palette = Palette; }
            }

            _btnSearch = new DarkButton("搜索") { Primary = true, Left = 794, Top = 2, Width = 74 };
            _btnRebuild = new DarkButton("重建索引") { Left = 876, Top = 2, Width = 86 };
            _btnNl = new DarkButton("自然语言") { Left = 970, Top = 2, Width = 86 };
            _btnFavorite = new DarkButton("加入收藏") { Left = 1062, Top = 2, Width = 86 };
            _btnKnowledge = new DarkButton("工程文档正文检索") { Left = 0, Top = 76, Width = 152, Height = 30, AccessibleName = "在当前工程目录中搜索文档正文" };
            _knowledgeHint = new Label { Left = 162, Top = 82, Width = 720, Height = 22, AutoEllipsis = true,
                ForeColor = Palette.TextDim, Font = new Font("Microsoft YaHei UI", 8.5F), BackColor = Palette.Bg,
                Text = "本地检索 · PDF 页码、Word 段落 / 表格、Excel 行、文本行 · 选择工程后可用" };
            _btnKnowledge.Palette = Palette;
            _btnKnowledge.Enabled = _project != null;

            _btnSearch.Click += delegate { DoSearch(); };
            _btnRebuild.Click += delegate { Rebuild(); };
            _btnNl.Click += delegate { NlSearch(); };
            _btnFavorite.Click += delegate { AddFavorite(); };
            _btnKnowledge.Click += delegate { StartKnowledgeSearch(); };

            _status = new Label
            {
                Left = 0, Top = 44, AutoSize = true, ForeColor = Palette.TextFaint,
                Font = new Font("Microsoft YaHei UI", 8.5F), BackColor = Palette.Bg,
                Text = "索引：" + (Store != null ? "准备中" : "")
            };

            top.Controls.AddRange(new Control[] { _query, _ext, _size, _time, _sort, _btnSearch, _btnRebuild, _btnNl, _btnFavorite, _status, _btnKnowledge, _knowledgeHint });

            _list = new DarkList { Dock = DockStyle.Fill };
            _list.Palette = Palette;
            _list.SetColumns(new[] { "名称", "路径", "大小", "修改时间" }, new[] { 300, 520, 110, 150 });
            _list.SelectionChanged += delegate { NotifySelection(); };
            _list.RowActivated += delegate { if (EntryActivated != null && CurrentEntry() != null) EntryActivated(CurrentEntry()); };

            Body.Controls.Add(_list);
            Body.Controls.Add(top);
            _list.BringToFront();

            top.Resize += delegate
            {
                int w = top.Width;
                _btnFavorite.Left = Math.Max(1062, w - 96);
                _btnNl.Left = _btnFavorite.Left - 100;
                _btnRebuild.Left = _btnNl.Left - 96;
                _btnSearch.Left = _btnRebuild.Left - 84;
                _sort.Left = _btnSearch.Left - 110;
                _time.Left = _sort.Left - 122;
                _size.Left = _time.Left - 122;
                _ext.Left = _size.Left - 124;
                _query.Width = Math.Max(160, _ext.Left - 12);
                _status.Top = 44;
                _knowledgeHint.Width = Math.Max(120, w - _knowledgeHint.Left - 8);
            };
        }

        public FileEntry CurrentEntry()
        {
            var row = _list.SelectedRow;
            return row == null ? null : row.Tag as FileEntry;
        }

        private void NotifySelection()
        {
            var e = CurrentEntry();
            if (e != null && EntrySelected != null) EntrySelected(e);
        }

        private void UpdateStatus()
        {
            if (_index == null) return;
            _status.Text = "索引：" + _index.State + " · " + _index.Count + " 条 · 根目录 " + _index.Roots.Count + " 个"
                + (_index.IsIndexing ? "（后台索引中…）" : "");
        }

        public void Rebuild()
        {
            if (_index == null) return;
            _status.Text = "正在重建索引…";
            _index.Rebuild();
            var t = new System.Windows.Forms.Timer { Interval = 700 };
            t.Tick += delegate
            {
                UpdateStatus();
                if (!_index.IsIndexing) { t.Stop(); t.Dispose(); DoSearch(); }
            };
            t.Start();
        }

        public void FocusQuery() { _query.Inner.Focus(); _query.Inner.SelectAll(); }

        public void ApplyQuery(SearchQuery q, bool runNow)
        {
            _query.Text = q.Text;
            _ext.SelectedIndex = 0;
            _size.SelectedIndex = 0;
            _time.SelectedIndex = 0;
            if (runNow) DoSearch(q);
        }

        private SearchQuery BuildQuery()
        {
            var q = new SearchQuery();
            q.Text = _query.Text.Trim();
            switch (_ext.SelectedIndex)
            {
                case 1: q.Exts.AddRange(new[] { ".doc", ".docx", ".txt", ".md", ".rtf" }); break;
                case 2: q.Exts.AddRange(new[] { ".xls", ".xlsx", ".csv" }); break;
                case 3: q.Exts.AddRange(new[] { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" }); break;
                case 4: q.Exts.AddRange(new[] { ".mp4", ".mkv", ".avi", ".mov", ".wmv" }); break;
                case 5: q.Exts.AddRange(new[] { ".mp3", ".wav", ".flac", ".m4a" }); break;
                case 6: q.Exts.AddRange(new[] { ".zip", ".7z", ".rar", ".gz" }); break;
                case 7: q.Exts.AddRange(new[] { ".exe", ".msi", ".bat", ".cmd", ".ps1" }); break;
                case 8: q.Exts.AddRange(new[] { ".cs", ".js", ".ts", ".py", ".java", ".cpp", ".h", ".html", ".css", ".sql", ".json", ".xml" }); break;
                case 9: q.Exts.Add(".pdf"); break;
            }
            switch (_size.SelectedIndex)
            {
                case 1: q.MinSize = 1024 * 1024; break;
                case 2: q.MinSize = 10L * 1024 * 1024; break;
                case 3: q.MinSize = 100L * 1024 * 1024; break;
                case 4: q.MinSize = 1024L * 1024 * 1024; break;
                case 5: q.MaxSize = 1024 * 1024; break;
            }
            long day = 24L * 3600 * 1000;
            long now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            switch (_time.SelectedIndex)
            {
                case 1: q.ModifiedAfter = now - day; break;
                case 2: q.ModifiedAfter = now - 7 * day; break;
                case 3: q.ModifiedAfter = now - 30 * day; break;
                case 4: q.ModifiedAfter = new DateTime(DateTime.Now.Year, 1, 1).ToUniversalTime().Ticks / 10000 - 62135596800000L; break;
            }
            switch (_sort.SelectedIndex)
            {
                case 1: q.SortBy = "mtime"; q.SortDesc = true; break;
                case 2: q.SortBy = "size"; q.SortDesc = true; break;
                case 3: q.SortBy = "path"; break;
                default: q.SortBy = "name"; break;
            }
            q.Limit = 800;
            return q;
        }

        private void IndexChanged() { SafeUi(delegate { if (!IsDisposed) { UpdateStatus(); DoSearch(); } }); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CancelKnowledgeSearch(false);
                if (_index != null) _index.Changed -= IndexChanged;
                if (_indexTimer != null) { _indexTimer.Dispose(); _indexTimer = null; }
            }
            base.Dispose(disposing);
        }

        public void DoSearch() { DoSearch(null); }

        public void DoSearch(SearchQuery forced)
        {
            var q = forced ?? BuildQuery();
            if (_projectRoot != null) q.Roots = new List<string> { _projectRoot };
            var project = _project;
            q.PathFilter = project == null ? (Func<string, bool>)null : project.IncludesPath;
            if (_index == null)
            {
                _status.Text = "索引服务未就绪";
                return;
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            _last = _index.Search(q);
            sw.Stop();
            _current = new List<FileEntry>();
            var rows = new List<ListRow>();
            foreach (var hit in _last.Hits)
            {
                var e = hit.Entry;
                if (project != null && !project.CanAccessPath(e.Path)) continue;
                _current.Add(e);
                rows.Add(new ListRow
                {
                    Icon = IconFor(e),
                    Cells = new[] { e.Name, e.Path, e.SizeText, UiKit.HumanTime(e.Mtime) },
                    Tag = e,
                    Tip = hit.Highlight
                });
            }
            _list.SetRows(rows);
            _status.Text = "命中 " + _last.TotalMatched + " 条，显示 " + rows.Count + " 条 · 用时 " + sw.ElapsedMilliseconds + " ms"
                + (_index.IsIndexing ? " · 正在索引，结果尚不完整" : "")
                + (string.IsNullOrEmpty(_last.Message) ? "" : " · " + _last.Message);
            if (Searched != null)
            {
                if (project != null) _last.Hits.RemoveAll(hit => !_current.Contains(hit.Entry));
                Searched(_last);
            }
            try { if (_history != null) _history.Record(new FileOpRecord { Id = "q" + DateTime.Now.Ticks, Ts = DateTimeOffset.Now.ToUnixTimeMilliseconds(), Op = "search", Source = q.Text, Ok = true, Detail = "命中 " + _last.TotalMatched }); } catch (Exception ex) { AppLog.Write("warn", "silent", "SearchView.cs:404 " + ex.Message); }
        }

        public static string IconFor(FileEntry e)
        {
            if (e.IsDir) return "📁";
            switch ((e.Ext ?? "").ToLowerInvariant())
            {
                case ".pdf": return "📕";
                case ".xls": case ".xlsx": case ".csv": return "📊";
                case ".doc": case ".docx": return "📘";
                case ".ppt": case ".pptx": return "📙";
                case ".png": case ".jpg": case ".jpeg": case ".gif": case ".bmp": case ".webp": return "🖼";
                case ".mp4": case ".mkv": case ".avi": case ".mov": return "🎬";
                case ".mp3": case ".wav": case ".flac": return "🎵";
                case ".zip": case ".7z": case ".rar": return "🗜";
                case ".exe": case ".msi": return "🚀";
                case ".cs": case ".js": case ".ts": case ".py": case ".java": case ".html": case ".css": case ".json": return "⌨";
                default: return "📄";
            }
        }

        private void AddFavorite()
        {
            var e = CurrentEntry();
            if (e == null) { _status.Text = "先选中一条结果再加入收藏"; return; }
            try
            {
                _library.AddFavorite(e.Path, "默认");
                _status.Text = "已加入收藏：" + e.Name;
            }
            catch (Exception ex) { _status.Text = "收藏失败：" + ex.Message; }
        }

        private void NlSearch()
        {
            var text = Prompt.Input(this, "自然语言搜索", "例如：最近修改的 Excel / 大于100MB的视频 / 包含校准记录 的文档", _query.Text, Palette);
            if (string.IsNullOrWhiteSpace(text)) return;
            var q = DeskBox.Ai.NlQuery.Parse(text);
            _status.Text = DeskBox.Ai.NlQuery.Explain(q);
            DoSearch(q);
        }

        private void StartKnowledgeSearch()
        {
            if (_knowledgeCancellation != null)
            {
                CancelKnowledgeSearch(true);
                return;
            }
            var project = _project;
            if (project == null)
            {
                _status.Text = "请先在顶部选择当前工程，再进行工程知识检索。";
                return;
            }
            string query = (_query.Text ?? "").Trim();
            if (query.Length == 0)
            {
                _status.Text = "输入需要检索的工程术语，再选择“工程文档正文检索”。";
                _query.Inner.Focus();
                return;
            }
            bool continuing = !string.IsNullOrEmpty(_knowledgeCursor)
                && string.Equals(_knowledgeQuery, query, StringComparison.Ordinal)
                && _knowledgeScope != null && _knowledgeScope.SameScope(project);
            if (!continuing)
            {
                ResetKnowledgeContinuation();
                _knowledgeQuery = query;
                _knowledgeScope = project;
            }
            string cursor = continuing ? _knowledgeCursor : "";
            var cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            _knowledgeCancellation = cancellation;
            _btnKnowledge.Text = "取消正文搜索";
            _knowledgeHint.Text = continuing ? "正在读取当前工程的下一批资料…" : "正在当前工程目录中读取本地资料…";
            _status.Text = continuing ? "正文续页在后台运行；工程切换时会丢弃迟到结果。" : "正文检索在后台运行；取消后不会保留迟到结果。";
            Task.Run(() =>
            {
                try { return KnowledgeSearchService.Search(project, project.Root, query, 300, cursor, token); }
                finally { cancellation.Dispose(); }
            })
                .ContinueWith(task => SafeUi(delegate { CompleteKnowledgeSearch(task, project, cancellation, token); }));
        }

        private void CancelKnowledgeSearch(bool updateStatus)
        {
            var running = _knowledgeCancellation;
            if (running == null) return;
            try { running.Cancel(); }
            catch (ObjectDisposedException) { return; }
            catch (Exception ex) { AppLog.Write("warn", "silent", "SearchView.cs:497 " + ex.Message); }
            _btnKnowledge.Text = "正在取消…";
            _btnKnowledge.Enabled = false;
            _knowledgeHint.Text = "已请求停止本地解析，正在等待子进程退出。";
            if (updateStatus) _status.Text = "取消请求已发送；后台解析退出后会更新状态。";
        }

        private void ResetKnowledgeContinuation()
        {
            _knowledgeCursor = "";
            _knowledgeQuery = "";
            _knowledgeScope = null;
            _knowledgeBatch = 0;
            _knowledgeScanned = 0;
        }

        private void UpdateKnowledgeButton()
        {
            if (_btnKnowledge == null) return;
            _btnKnowledge.Text = string.IsNullOrEmpty(_knowledgeCursor) ? "工程文档正文检索" : "继续扫描下一批";
            _btnKnowledge.Enabled = _project != null && _knowledgeCancellation == null;
        }

        private void CompleteKnowledgeSearch(Task<KnowledgeSearchOutcome> task, ProjectContext project, CancellationTokenSource cancellation, CancellationToken token)
        {
            if (!ReferenceEquals(_knowledgeCancellation, cancellation)) { cancellation.Dispose(); return; }
            _knowledgeCancellation = null;
            UpdateKnowledgeButton();
            if (_project == null || !_project.SameScope(project))
            {
                _status.Text = "工程已切换；已忽略旧工程的检索结果。";
                _knowledgeHint.Text = "请在当前工程中重新搜索。";
                return;
            }
            if (token.IsCancellationRequested)
            {
                _status.Text = "工程资料检索已取消。";
                _knowledgeHint.Text = string.IsNullOrEmpty(_knowledgeCursor) ? "没有保留已取消的检索结果。" : "续页已取消；上批次定位仍有效，可以稍后继续。";
                return;
            }
            if (task.IsFaulted)
            {
                _status.Text = "工程资料检索失败：" + (task.Exception == null ? "未知错误" : task.Exception.GetBaseException().Message);
                _knowledgeHint.Text = "请检查文件权限、解析环境及原始资料。";
                return;
            }
            var result = task.IsCanceled ? null : task.Result;
            if (result == null || !result.Ok)
            {
                _status.Text = result == null ? "工程资料检索已取消。" : result.Error;
                if (result != null && (result.Error ?? "").Contains("续页位置已失效"))
                {
                    ResetKnowledgeContinuation();
                    UpdateKnowledgeButton();
                    _knowledgeHint.Text = "工程资料已变化；续页位置失效，请从头重新搜索。";
                }
                else _knowledgeHint.Text = string.IsNullOrEmpty(_knowledgeCursor) ? "没有生成检索结果。" : "没有生成新结果；上批定位仍保留，可稍后重试。";
                return;
            }
            _knowledgeBatch++;
            _knowledgeScanned += result.Scanned;
            _knowledgeCursor = result.NextCursor ?? "";
            UpdateKnowledgeButton();
            _status.Text = "正文检索第 " + _knowledgeBatch + " 批 · 累计扫描 " + _knowledgeScanned + " 份 · 本批命中 " + result.Hits.Count +
                (result.Incomplete ? " · 仍有后续文档" : " · 当前工程范围已扫描完成") +
                (result.Issues.Count > 0 ? " · 本批读取失败 " + result.Issues.Count + " 份" : "");
            _knowledgeHint.Text = result.Incomplete ? "当前批次结果已保留；可继续检索下一批工程资料。" : "结果保留原始来源位置与文件 SHA-256；DeskBox 不会把资料发送给外部模型。";
            ShowKnowledgeResults(result, project, _knowledgeBatch, _knowledgeScanned);
        }

        private void ShowKnowledgeResults(KnowledgeSearchOutcome result, ProjectContext project, int batchNumber, int totalScanned)
        {
            using (var dialog = new Form
            {
                Text = "工程知识检索 · " + project.Name,
                ClientSize = new Size(980, 590), MinimumSize = new Size(760, 440),
                StartPosition = FormStartPosition.CenterParent, BackColor = Palette.Bg, ForeColor = Palette.Text,
                Font = new Font("Microsoft YaHei UI", 9F), AutoScaleMode = AutoScaleMode.Dpi
            })
            {
                var header = new Label { Dock = DockStyle.Top, Height = 48, Padding = new Padding(14, 12, 10, 6),
                    Text = "“" + result.Query + "” · 本机内容搜索 · 每条命中带来源定位及 SHA-256",
                    ForeColor = Palette.Text, BackColor = Palette.HeaderBg, AutoEllipsis = true };
                var footer = new Panel { Dock = DockStyle.Bottom, Height = 48, BackColor = Palette.HeaderBg };
                var status = new Label { Dock = DockStyle.Fill, Padding = new Padding(12, 13, 4, 4), ForeColor = Palette.TextDim,
                    Text = result.Hits.Count == 0 ? "没有匹配资料。确认索引目录内有支持格式且包含可提取的文字。" :
                    result.Hits.Count + " 条相关命中 · 相同文件最多展示 3 个位置" + (result.Incomplete ? " · 扫描到 100 份文档后停止，结果不完整" : "") +
                    (result.Issues.Count > 0 ? " · 读取失败 " + result.Issues.Count + " 份" : "") };
                var close = new DarkButton("关闭") { Dock = DockStyle.Right, Width = 92, Palette = Palette };
                close.Click += delegate { dialog.Close(); };
                var nextBatch = new DarkButton("继续扫描下一批") { Dock = DockStyle.Right, Width = 142, Palette = Palette,
                    AccessibleName = "继续搜索当前工程的下一批文档", Visible = result.Incomplete && !string.IsNullOrEmpty(result.NextCursor) };
                nextBatch.Click += delegate
                {
                    if (_project == null || !_project.SameScope(project))
                    {
                        MessageBox.Show(dialog, "工程已切换；请回到当前工程重新开始检索。", "续页已停止", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        dialog.Close();
                        return;
                    }
                    dialog.DialogResult = DialogResult.Retry;
                    dialog.Close();
                };
                var showIssues = new DarkButton("查看读取错误") { Dock = DockStyle.Right, Width = 116, Palette = Palette, Visible = result.Issues.Count > 0 };
                showIssues.Click += delegate
                {
                    var text = string.Join("\r\n\r\n", result.Issues.Take(10).Select(issue => issue.Path + "\r\n" + issue.Error).ToArray());
                    MessageBox.Show(dialog, text + (result.Issues.Count > 10 ? "\r\n\r\n其余读取问题未显示。" : ""),
                        "文档读取错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                };
                status.Text = result.Hits.Count == 0 ? "第 " + batchNumber + " 批 · 已扫描 " + totalScanned + " 份 · 本批没有匹配资料" :
                    "第 " + batchNumber + " 批 · 已扫描 " + totalScanned + " 份 · 本批 " + result.Hits.Count + " 条命中 · 相同文件最多展示 3 个位置";
                if (result.Incomplete) status.Text += " · 还有后续批次";
                if (result.Issues.Count > 0) status.Text += " · 本批读取失败 " + result.Issues.Count + " 份";
                footer.Controls.Add(status); footer.Controls.Add(close); footer.Controls.Add(showIssues); footer.Controls.Add(nextBatch);

                var detail = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.FixedSingle,
                    BackColor = Palette.Panel, ForeColor = Palette.Text, Font = new Font("Microsoft YaHei UI", 9.5F),
                    DetectUrls = false, WordWrap = true, AccessibleName = "检索命中原文摘录和来源",
                    Text = result.Hits.Count == 0 ? "没有正文命中。\r\n\r\n确认当前工程目录下有支持格式且包含可提取文字的文件。扫描件 PDF 不在正文检索中运行 OCR。" : "选择一条命中以查看原文摘录。" };
                var openFolder = new DarkButton("定位原文件") { Dock = DockStyle.Bottom, Height = 38, Palette = Palette };
                var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 10, 10, 10), BackColor = Palette.Bg };
                right.Controls.Add(detail); right.Controls.Add(openFolder);
                var rows = new DarkList { Dock = DockStyle.Left, Width = 420, Palette = Palette, AutoFitColumns = true, RowHeight = 42 };
                rows.AccessibleName = "工程知识检索结果";
                rows.SetColumns(new[] { "文件", "原文位置", "匹配度" }, new[] { 210, 130, 72 });
                rows.SetRows(result.Hits.Select(hit => new ListRow
                {
                    Cells = new[] { hit.DisplayPath, hit.Source, hit.Score.ToString() }, Tag = hit,
                    Tip = hit.DisplayPath + " · " + hit.Source + " · " + string.Join("、", hit.MatchedTerms.ToArray())
                }).ToList());
                Action showSelected = delegate
                {
                    var hit = rows.SelectedRow == null ? null : rows.SelectedRow.Tag as KnowledgeSearchHit;
                    if (hit == null) { detail.Text = "选择一条命中以查看原文摘录。"; openFolder.Enabled = false; return; }
                    detail.Text = hit.DisplayPath + "\r\n原文位置：" + hit.Source + "\r\n匹配词：" + string.Join("、", hit.MatchedTerms.ToArray()) +
                        "\r\n确定性相关度分数：" + hit.Score + "\r\n\r\n原文摘录\r\n" + hit.Excerpt +
                        "\r\n\r\nSHA-256\r\n" + hit.Sha256 +
                        "\r\n\r\nSHA-256 用于识别本次搜索读取的文件版本，不代表该文件具有防篡改存储或合规签名。";
                    openFolder.Enabled = true;
                };
                rows.SelectionChanged += delegate { showSelected(); };
                openFolder.Enabled = false;
                Action locate = delegate
                {
                    var hit = rows.SelectedRow == null ? null : rows.SelectedRow.Tag as KnowledgeSearchHit;
                    if (hit == null) return;
                    if (!_project.SameScope(project) || !project.CanAccessPath(hit.Path) || !File.Exists(hit.Path))
                    { MessageBox.Show(dialog, "工程已切换或原文件已移动；请重新运行检索。", "来源不可用", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                    try { Process.Start("explorer.exe", "/select,\"" + hit.Path + "\""); }
                    catch (Exception ex) { MessageBox.Show(dialog, "无法定位原文件：" + global::DeskBox.AppLog.Redact(ex.Message), "定位失败", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                };
                openFolder.Click += delegate { locate(); };
                rows.RowActivated += delegate { locate(); };
                dialog.Controls.Add(right); dialog.Controls.Add(rows); dialog.Controls.Add(footer); dialog.Controls.Add(header);
                if (rows.RowCount > 0) rows.SelectIndex(0);
                var answer = dialog.ShowDialog(this);
                if (answer == DialogResult.Retry && _project != null && _project.SameScope(project)) StartKnowledgeSearch();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
        }
    }
}
