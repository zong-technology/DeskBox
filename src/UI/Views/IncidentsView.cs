using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Sync;

namespace DeskBox.UI.Views
{
    public partial class IncidentsView : ViewBase
    {
        private readonly LocalSyncCoordinator _sync;
        private readonly WorkspaceStore _projects;
        private ProjectContext _project;
        public void SetProjectContext(ProjectContext project)
        {
            bool changed = (_project == null ? "" : _project.Id) != (project == null ? "" : project.Id);
            _project = project;
            if (changed)
            {
                _list.SelectIndex(-1);
                FitResults();
                _search.Text = "";
            }
            ReloadData();
        }
        private DarkList _list;
        private DarkInput _search;
        private DarkSelect _filter;
        private Label _summary;
        private TextBox _detailText;
        private Panel results, inspector;
        private int Px(int value) { return TiaWorkbenchStyle.Pixels(this, value); }

        public override void UseReferenceLayout()
        {
            base.UseReferenceLayout();
            SetReadingSurfaces();
            FitResults();
        }

        public override void ApplyPalette(Palette palette)
        {
            base.ApplyPalette(palette);
            SetReadingSurfaces();
        }

        private void SetReadingSurfaces()
        {
            BackColor = Body.BackColor = Color.Transparent;
            inspector.BackColor = _detailText.BackColor = Palette.CardBg;
            results.BackColor = Palette.Line;
            _detailText.ForeColor = Palette.Text;
            _summary.BackColor = Palette.HeaderBg;
            _summary.ForeColor = Palette.TextDim;
            attachmentSummary.Palette = Palette;
            attachmentPhoto.BackColor = Palette.HeaderBg;
        }

        private void ShowSelection()
        {
            var row = _list.SelectedRow == null ? null : _list.SelectedRow.Tag as SyncRecord;
            var item = row == null ? null : Json.FromJson<IncidentDto>(row.Json);
            ShowAttachments(item);
            if (item == null) { _detailText.Text = "请选择事件，查看现象与处理措施。"; return; }
            _detailText.Text = StateText(item.Status) + "   /   " + item.Severity + "   ·   版本 " + row.Version
                + "\r\n\r\n现象描述\r\n" + item.Description
                + "\r\n\r\n项目：" + ProjectName(item.ProjectId) + "\r\n设备：" + item.Equipment + "\r\n负责人：" + item.Owner
                + "\r\n\r\n调查 / 根因\r\n" + item.Cause + "\r\n\r\n处理措施\r\n" + item.Solution
                + "\r\n\r\n更新时间：" + (item.UpdatedAt > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(item.UpdatedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm") : "—");
        }

        private void FitResults()
        {
            if (results.Width <= 0 || results.Height <= 0) return;
            bool stacked = results.Width < Px(855) && results.Height > Px(295);
            inspector.Padding = new Padding(Px(14));
            inspector.Dock = stacked ? DockStyle.Bottom : DockStyle.Right;
            if (stacked) inspector.Height = results.Height * 41 / 100;
            else inspector.Width = Math.Min(Px(365), results.Width * 34 / 100);
            _list.AutoFitColumns = false;
            int available = Math.Max(1, _list.Width - 26);
            int status = Px(72), severity = Px(53);
            int equipment = available >= Px(475) ? Math.Min(Px(200), available * 25 / 100) : 0;
            int owner = available >= Px(670) ? Px(83) : 0;
            int time = available >= Px(760) ? Px(131) : 0;
            int description = Math.Max(Px(78), available - status - severity - equipment - owner - time);
            _list.SetColumns(new[] { "状态", "级别", _project == null ? "项目 / 设备" : "设备 / 位号", "事件描述", "负责人", "更新时间" },
                new[] { status, severity, equipment, description, owner, time });
        }

        public static readonly string[] States = { "open", "investigating", "resolved", "closed" };
        public static string StateText(string state) { int index=Array.IndexOf(States,state); return index<0?state:new[]{"待处理","调查中","已解决","已关闭"}[index]; }
        public IncidentsView(Store store, LocalSyncCoordinator sync, WorkspaceStore projects) : base(store,"FIELD OPERATIONS / 现场事件","设备问题 · 项目关联 · 调查与措施 · 手机和电脑同步")
        {
            _sync=sync;_projects=projects;
            var toolbar = new FlowLayoutPanel { Name = "incident-toolbar", Dock = DockStyle.Top, WrapContents = true,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, Px(4), 0, Px(4)) };
            var add=new DarkButton("新建现场事件"){Name="incident-create",Width=140,Palette=Palette,Primary=true}; add.Click+=delegate{Edit(null);};
            var edit=new DarkButton("查看 / 处理"){Name="incident-update",Width=120,Palette=Palette}; edit.Click+=delegate{if(_list.SelectedRow!=null)Edit(_list.SelectedRow.Tag as SyncRecord);else _summary.Text="先选择一项现场事件";};
            _search=new DarkInput{Width=250,Palette=Palette,Placeholder="搜索项目、设备、现象或负责人"};_search.Inner.TextChanged+=delegate{ReloadData();};
            _filter=new DarkSelect(new[]{"全部状态","待处理","调查中","已解决","已关闭"}){Width=120,Palette=Palette};_filter.SelectedIndex=0;_filter.SelectedIndexChanged+=delegate{ReloadData();};
            var instruments = new DarkButton("仪表资产…") { Name = "instrument-workbench-open", Width = 105, Palette = Palette };
            instruments.Click += delegate { InstrumentRegisterForm.Open(FindForm(), () => _projects.Context); };
            var linked = new DarkButton("关联仪表…") { Name = "instrument-incident-reverse", Width = 105, Palette = Palette };
            linked.Click += delegate
            {
                var record = _list.SelectedRow == null ? null : _list.SelectedRow.Tag as SyncRecord;
                var item = record == null ? null : Json.FromJson<IncidentDto>(record.Json);
                var project = _projects.Context;
                if (item == null || project == null || item.ProjectId != project.Id)
                {
                    _summary.Text = "请在当前工程项目内选择现场事件。";
                    return;
                }
                InstrumentRegisterForm.Open(FindForm(), () => _projects.Context, targetKind: InstrumentService.IncidentTarget, targetId: record.Id);
            };
            var communications = new DarkButton("通信资料…") { Name = "communication-workbench-open", Width = 105, Palette = Palette };
            communications.Click += delegate { EngineeringDataForm.Open(FindForm(), () => _projects.Context, category: "通信资料"); };
            var screenshot = new DarkButton("截图取证…") { Name = "incident-screen-capture", Width = 105, Palette = Palette };
            screenshot.Click += async delegate
            {
                var item = SelectedProjectIncident();
                if (item != null && await ScreenEvidenceForm.Open(FindForm(), () => _projects.Context, ScreenEvidenceMode.Display, incidentId: item.Id)
                    && !IsDisposed) _summary.Text = "截图证据已归档，可在“关联证据”查看。";
            };
            var evidence = new DarkButton("关联证据…") { Name = "incident-evidence-open", Width = 105, Palette = Palette };
            evidence.Click += delegate
            {
                var item = SelectedProjectIncident();
                if (item != null) ValidationCenterForm.Open(FindForm(), () => _projects.Context, incidentId: item.Id);
            };
            var cases = new DarkButton("故障案例…") { Name = "incident-case-library-open", Width = 105, Palette = Palette };
            cases.Click += delegate
            {
                var project = _projects.Context;
                if (project == null) { _summary.Text = "请先选择工程项目，再查阅故障案例。"; return; }
                var selected = _list.SelectedRow == null ? null : _list.SelectedRow.Tag as SyncRecord;
                FaultCaseForm.Open(FindForm(), () => _projects.Context, selected == null ? "" : selected.Id);
            };
            var media = new DarkButton("照片与视频…") { Name = "incident-media-open-editor", Palette = Palette };
            media.Click += delegate
            {
                if (SelectedProjectIncident() != null) Edit(_list.SelectedRow.Tag as SyncRecord, true);
            };
            _filter.Width = _filter.MeasureItemsWidth() + Px(8);
            _search.Width = Px(265);
            _search.AccessibleName = "搜索现场事件";
            _search.UseDrawnPlaceholder = true;
            _filter.AccessibleName = "事件状态";
            toolbar.Controls.AddRange(new Control[] { add, edit, media, screenshot, evidence, cases, instruments, linked, communications, _search, _filter });
            foreach (Control child in toolbar.Controls)
            {
                child.Margin = new Padding(Px(3), Px(3), Px(3), Px(3));
                child.Height = Px(36);
                child.BackColor = Color.Transparent;
                var button = child as DarkButton;
                if (button == null) continue;
                button.Font = UiKit.CachedFont("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
                button.Width = TextRenderer.MeasureText(button.Text, button.Font).Width + Px(23);
                button.AccessibleName = button.Text;
            }
            _summary = new Label { Name = "incident-summary", Dock = DockStyle.Bottom, Height = Px(37), ForeColor = Palette.TextDim,
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AccessibleRole = AccessibleRole.StatusBar };
            _list = new DarkList { Name = "project-incident-list", Dock = DockStyle.Fill, Palette = Palette, RowHeight = Px(43),
                CardSurface = true, ScaleHeaderWithFont = true, ShowKeyboardFocus = true, WrapCells = true, AccessibleName = "现场事件列表" };
            _list.RowActivated += delegate { if (_list.SelectedRow != null) Edit(_list.SelectedRow.Tag as SyncRecord); };
            _list.SelectionChanged += delegate { ShowSelection(); };
            inspector = new Panel { Name = "incident-inspector", Dock = DockStyle.Right, Padding = new Padding(Px(15)), BackColor = Palette.CardBg };
            _detailText = new TextBox { Name = "incident-detail", Dock = DockStyle.Fill, ForeColor = Palette.Text, BackColor = Palette.CardBg,
                Font = UiKit.CachedFont("Microsoft YaHei UI", 10, FontStyle.Regular), Multiline = true, ReadOnly = true, WordWrap = true,
                ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, AccessibleName = "当前事件完整详情" };
            inspector.Controls.Add(_detailText);
            AddAttachmentSummary();
            results = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg };
            results.Controls.AddRange(new Control[] { _list, inspector });
            results.SizeChanged += delegate { FitResults(); };
            Body.Controls.AddRange(new Control[] { results, toolbar, _summary });
            FitResults();
            _sync.Changed+=Changed;ReloadData();
        }

        internal void RevealRecord(string id)
        {
            int index = _list.Rows.FindIndex(row => ((SyncRecord)row.Tag).Id == id);
            if (index < 0 && _project != null && _sync.Incidents.Any(item => item.Id == id && item.ProjectId == _project.Id))
            {
                _search.Text = "";
                _filter.SelectedIndex = 0;
                index = _list.Rows.FindIndex(row => ((SyncRecord)row.Tag).Id == id);
            }
            _list.SelectIndex(index);
            if (index < 0) _summary.Text = "该事件已删除、移出项目或无法访问。";
            else _list.Focus();
        }

        private IncidentDto SelectedProjectIncident()
        {
            var record = _list.SelectedRow == null ? null : _list.SelectedRow.Tag as SyncRecord;
            var item = record == null ? null : Json.FromJson<IncidentDto>(record.Json);
            var project = _projects.Context;
            if (item != null && project != null && item.ProjectId == project.Id) return item;
            _summary.Text = "请在当前工程项目内选择现场事件。";
            return null;
        }
        private string ProjectName(string id) { var project=_projects.Items.FirstOrDefault(p=>p.Id==id);return project==null?(string.IsNullOrEmpty(id)?"未关联项目":id):project.Name; }
        private void ReloadData()
        {
            if(_list==null)return;
            var rows=_sync.Sync.Records.Where(r=>r.EntityType=="incident"&&!r.Deleted).Select(r=>new{Record=r,Item=Json.FromJson<IncidentDto>(r.Json)}).Where(x=>x.Item!=null&&(_project==null||x.Item.ProjectId==_project.Id)).OrderByDescending(x=>x.Item.UpdatedAt).ToList();
            var query=(_search.Text??"").Trim();int state=_filter.SelectedIndex;
            var selected = _list.SelectedRow == null ? null : (SyncRecord)_list.SelectedRow.Tag;
            var visibleRows = rows.Where(x=>(state<=0||x.Item.Status==States[state-1])&&(query.Length==0||(ProjectName(x.Item.ProjectId)+" "+x.Item.Equipment+" "+x.Item.Description+" "+x.Item.Owner+" "+x.Item.Cause+" "+x.Item.Solution).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))
                .Select(x =>
                {
                    var equipment = string.IsNullOrWhiteSpace(x.Item.Equipment) ? "—" : x.Item.Equipment;
                    var scope = ProjectName(x.Item.ProjectId);
                    var updated = x.Item.UpdatedAt <= 0 ? "—" :
                        DateTimeOffset.FromUnixTimeMilliseconds(x.Item.UpdatedAt).LocalDateTime.ToString("MM-dd HH:mm");
                    return new ListRow
                    {
                        Cells = new[] { StateText(x.Item.Status), x.Item.Severity,
                            _project == null ? scope + "\r\n" + equipment : equipment, x.Item.Description, x.Item.Owner, updated },
                        Tag = x.Record, Tip = scope + " · " + equipment + "\r\n" + x.Item.Description,
                        Accent = x.Item.Severity == "S1" ? TiaWorkbenchStyle.Error(Palette) : (Color?)null
                    };
                }).ToList();
            int selectedIndex = selected == null ? -1 : visibleRows.FindIndex(row => ((SyncRecord)row.Tag).Id == selected.Id);
            _list.SetRows(visibleRows);
            _summary.Text="共 "+rows.Count+" 项 · 待处理 "+rows.Count(x=>x.Item.Status=="open")+" · 调查中 "+rows.Count(x=>x.Item.Status=="investigating")+" · 已关闭 "+rows.Count(x=>x.Item.Status=="closed")+" · 影像仅存本机";
            if (selectedIndex >= 0) _list.SelectIndex(selectedIndex);
            else if (_detailText != null && _list.RowCount > 0) _list.SelectIndex(0);
            else if (_detailText != null) _detailText.Text = rows.Count == 0
                ? "暂无现场事件。\r\n\r\n新建事件后，可以附上现场照片或视频。" : "没有匹配的事件，请检查搜索词或状态。";
        }
        private void Edit(SyncRecord record, bool focusAttachments = false)
        {
            var item = record == null ? new IncidentDto { Id = Guid.NewGuid().ToString("N"),
                ProjectId = _project == null ? "" : _project.Id } : Json.FromJson<IncidentDto>(record.Json);
            if (item == null || (_project != null && item.ProjectId != _project.Id)) return;
            using (var dialog = new IncidentEditorForm(_sync, _projects, _project, item, record == null ? 0 : record.Version,
                Palette, focusAttachments))
            {
                dialog.ShowDialog(this);
                if (IsDisposed) return;
                ReloadData();
                if (dialog.SavedId.Length == 0) return;
                RevealRecord(dialog.SavedId);
                if (_list.SelectedRow != null) _summary.Text = dialog.Receipt;
                Store.Log("info", "incident", "保存现场事件：" + dialog.SavedId);
            }
        }
        private void Changed(){if(IsDisposed)return;if(InvokeRequired){try{BeginInvoke(new Action(ReloadData));}catch (Exception ex) { AppLog.Write("warn", "silent", "IncidentsView.cs " + ex.Message); }}else ReloadData();}
        protected override void OnActivated(){ReloadData();}
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _sync.Changed -= Changed;
                ClearAttachmentPreview();
            }
            base.Dispose(disposing);
        }
    }
}
