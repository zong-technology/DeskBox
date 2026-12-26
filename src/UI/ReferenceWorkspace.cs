using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DeskBox.Ai;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.Fs;
using DeskBox.Native;
using DeskBox.Sync;

namespace DeskBox.UI
{
    /// <summary>The selected twelve-page native workspace. Services remain shared with the classic workspace.</summary>
    public partial class ReferenceWorkspace : UserControl
    {
        private readonly Store _store;
        private readonly WorkspaceStore _projects;
        private readonly LocalSyncCoordinator _sync;
        private readonly CloudSyncAgent _cloud;
        private readonly ChatService _chat;
        private readonly ProviderStore _providers;
        private readonly Automation.WorkflowEngine _workflows;
        private readonly FileLibrary _library;
        private readonly Func<string,UserControl> _legacyFactory;
        private readonly Dictionary<string,Control> _pages=new Dictionary<string,Control>();
        private readonly Dictionary<string,Action> _reload=new Dictionary<string,Action>();
        private readonly Dictionary<string,Views.ViewBase> _serviceViews=new Dictionary<string,Views.ViewBase>();
        private readonly Dictionary<string,DarkButton> _nav=new Dictionary<string,DarkButton>();
        private readonly Dictionary<string,Label> _navGroups = new Dictionary<string,Label>();
        private readonly List<Font> _fonts=new List<Font>();
        private Palette _p;
        private Panel _content,_rail,_railBody;
        private FlowLayoutPanel _subnav;
        private Label _status;
        private DarkButton _dashboardNotifications, _navigationToggle;
        private readonly NotificationStore _notifications;
        private ProjectPicker _projectPicker;
        private DarkSelect _mode;
        private bool _updatingPicker;
        private bool _layingOutRail;
        private readonly ToolTip _railTips = new ToolTip { ShowAlways = true };
        private DarkInput _globalSearch;
        private Image _factory;
        private string _current="home";
        public event Action ClassicRequested;
        public event Action<string> FileAiRequested;
        public event Action<string> TiaFileRequested;
        public event Action<string> PageChanged;
        public string CurrentPage{get{return _current;}}
        public static readonly string[] ReferencePages = EngineeringNavigation.Routes;

        public ReferenceWorkspace(Store store,WorkspaceStore projects,LocalSyncCoordinator sync,CloudSyncAgent cloud,ChatService chat,ProviderStore providers,Automation.WorkflowEngine workflows,FileLibrary library,Func<string,UserControl> legacyFactory, NotificationStore notifications = null)
        {
            _store=store;_projects=projects;_sync=sync;_cloud=cloud;_chat=chat;_providers=providers;_workflows=workflows;_library=library;_legacyFactory=legacyFactory;
            _notifications = notifications;
            _p=Palette.For(store.Settings.Theme,store.Settings.Accent);
            Dock=DockStyle.Fill;BackColor=_p.Bg;Font=FontOf(9);SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
            using(var stream=typeof(ReferenceWorkspace).Assembly.GetManifestResourceStream("DeskBox.EngineeringFactory")){if(stream!=null)using(var image=Image.FromStream(stream))_factory=new Bitmap(image);}
            BuildShell();_projects.Changed+=DataChanged;_sync.Changed+=DataChanged;_cloud.Changed+=CloudChanged;Navigate("home");
        }
        private Font FontOf(float size,bool bold=false){var found=_fonts.FirstOrDefault(f=>f.Size==size&&f.Bold==bold);if(found!=null)return found;var font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular);_fonts.Add(font);return font;}
        private Label TextLabel(string text,float size=9.5f,bool bold=false,Color? color=null){return new Label{Text=text,UseMnemonic=false,AutoEllipsis=true,ForeColor=color??_p.Text,BackColor=Color.Transparent,Font=FontOf(size,bold)};}
        private DarkButton Button(string text,Action action,bool primary=false,int width=108){var b=new DarkButton(text){Palette=_p,BackColor=_p.Bg,Primary=primary,Width=width,Height=34,Margin=new Padding(0,0,10,0)};b.Click+=delegate{try{action();}catch(Exception ex){_status.Text=ex.Message;}};return b;}
        private DarkInput Input(string hint,int width=250){return new DarkInput{Placeholder=hint,Palette=_p,Width=width,Height=34,Margin=new Padding(0,0,10,0)};}
        private int WorkbenchPixels(int logical) { return Views.TiaWorkbenchStyle.Pixels(this, logical); }

        private Panel Page(string title, string subtitle, bool panorama = false)
        {
            var scene = panorama ? new AlpineBand() : null;
            var page = (Panel)scene ?? new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = _p.Bg;
            page.AccessibleDescription = subtitle;
            page.Padding = new Padding(WorkbenchPixels(16), WorkbenchPixels(8), WorkbenchPixels(16), WorkbenchPixels(10));
            var heading = panorama ? new Panel { BackColor = Color.Transparent } : new AlpineBand();
            heading.Name = "page-heading";
            heading.Dock = DockStyle.Top;
            var label = TextLabel(title, 17, true, AlpineBand.TitleInk);
            label.Name = "engineering-page-title";
            label.TextAlign = ContentAlignment.MiddleLeft;
            var hint = TextLabel(subtitle, 9.5f, false, AlpineBand.HintInk);
            hint.TextAlign = ContentAlignment.MiddleLeft;
            _railTips.SetToolTip(label, subtitle);
            heading.Controls.AddRange(new Control[] { label, hint });
            bool arranging = false;
            Action arrange = delegate
            {
                if (arranging || heading.Width < 1) return;
                arranging = true;
                try
                {
                    int gap = WorkbenchPixels(8);
                    int row = Math.Max(WorkbenchPixels(38), label.Font.Height + gap);
                    int titleWidth = TextRenderer.MeasureText(label.Text, label.Font).Width + gap;
                    var actions = heading.Controls.OfType<DarkButton>().OrderBy(button => button.TabIndex).ToArray();
                    int right = heading.ClientSize.Width - gap;
                    foreach (var button in actions.Reverse())
                    {
                        int width = TextRenderer.MeasureText(button.Text, button.Font).Width + WorkbenchPixels(20);
                        button.SetBounds(right - width, gap / 2, width, row - gap);
                        right -= width + gap;
                    }
                    bool stacked = actions.Length > 0 && right < titleWidth + 2 * gap;
                    if (stacked)
                    {
                        int x = 0;
                        int y = row;
                        foreach (var button in actions)
                        {
                            if (x > 0 && x + button.Width > heading.Width) { x = 0; y += row; }
                            button.Location = new Point(x, y);
                            x = button.Right + gap;
                        }
                        right = heading.ClientSize.Width;
                    }
                    bool tall = panorama && !stacked && page.ClientSize.Height >= WorkbenchPixels(535);
                    int titleSpace = Math.Max(1, right - 2 * gap);
                    int hintLeft = tall ? 2 * gap : 3 * gap + titleWidth;
                    int headingInset = tall ? Math.Min(3 * gap, Math.Max(gap, (page.Height - WorkbenchPixels(520)) / 8)) : 0;
                    label.SetBounds(2 * gap, headingInset, Math.Min(titleWidth, titleSpace), row);
                    hint.SetBounds(hintLeft, tall ? headingInset + row : 0, Math.Max(0, Math.Min(right, heading.Width * 54 / 100) - hintLeft),
                        tall ? hint.Font.Height + gap : row);
                    hint.Visible = hint.Width >= TextRenderer.MeasureText(subtitle, hint.Font).Width;
                    heading.Height = tall ? hint.Bottom + headingInset : (stacked ? actions.Last().Bottom : row) + gap / 2;
                    if (scene != null) scene.Horizon = page.Padding.Top + heading.Height;
                    if (tall) foreach (var button in actions) button.Top = (heading.Height - button.Height) / 2;
                }
                finally { arranging = false; }
            };
            heading.SizeChanged += delegate { arrange(); };
            if (panorama) page.SizeChanged += delegate { arrange(); };
            heading.ControlAdded += delegate(object sender, ControlEventArgs e) { e.Control.TextChanged += delegate { arrange(); }; arrange(); };
            page.Controls.Add(heading);
            arrange();
            return page;
        }

        private void SetPageActions(Panel page, params DarkButton[] buttons)
        {
            var heading = page.Controls["page-heading"];
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].TabIndex = i;
                buttons[i].BackColor = Color.Transparent;
                buttons[i].Font = FontOf(9.5f);
                heading.Controls.Add(buttons[i]);
            }
        }

        private FlowLayoutPanel Toolbar()
        {
            var host = new FlowLayoutPanel
            {
                Dock = DockStyle.Top, Height = WorkbenchPixels(44), WrapContents = false,
                AutoScroll = true, BackColor = _p.Bg, Padding = new Padding(0, 4, 0, 4)
            };
            host.ControlAdded += delegate(object sender, ControlEventArgs args)
            {
                var button = args.Control as DarkButton;
                if (button == null) return;
                button.Height = Math.Max(button.Height, WorkbenchPixels(34));
                int measured = TextRenderer.MeasureText(button.Text, button.Font).Width;
                button.Width = Math.Max(button.Width, measured + WorkbenchPixels(14));
            };
            return host;
        }
        private Panel Card(string title="")
        {
            var card=new ReferenceCard(_p){Margin=new Padding(0,0,DesignTokens.Space12,DesignTokens.Space12),Padding=new Padding(DesignTokens.Space16)};
            if(title.Length>0){int separator=title.IndexOf('/');string primary=separator>=0?title.Substring(separator+1).Trim():title;string secondary=separator>=0?title.Substring(0,separator).Trim():"";var heading=new Panel{Dock=DockStyle.Top,Height=36,BackColor=Color.Transparent};var label=TextLabel(primary,11,true);label.TextAlign=ContentAlignment.MiddleLeft;label.Dock=DockStyle.Fill;heading.Controls.Add(label);if(secondary.Length>0){var code=TextLabel(secondary,8,false,_p.TextFaint);code.Dock=DockStyle.Right;code.Width=Math.Min(180,secondary.Length*10+20);code.TextAlign=ContentAlignment.MiddleRight;heading.Controls.Add(code);label.BringToFront();}card.Controls.Add(heading);}return card;
        }
        private DarkList List(string[] columns,int[] widths){var list=new DarkList{Dock=DockStyle.Fill,Palette=_p,CardSurface=true,AutoFitColumns=true,RowHeight=43,Font=FontOf(9.5f)};list.SetColumns(columns,widths);return list;}
        private void AddMain(Panel page,Control body,Control toolbar=null){var heading=page.Controls[0];page.Controls.Add(body);body.Dock=DockStyle.Fill;if(toolbar!=null)page.Controls.Add(toolbar);page.Controls.SetChildIndex(heading,page.Controls.Count-1);if(toolbar!=null)page.Controls.SetChildIndex(toolbar,1);page.Controls.SetChildIndex(body,0);}
        private void BuildShell()
        {
            var header = new Panel { Name = "engineering-header", TabIndex = 0, Dock = DockStyle.Top, BackColor = _p.HeaderBg };
            var brand = TextLabel("DeskBox", 13, true);
            brand.Name = "engineering-brand";
            brand.TextAlign = ContentAlignment.MiddleLeft;
            brand.Paint += delegate(object sender, PaintEventArgs e)
            {
                int side = WorkbenchPixels(26);
                int left = WorkbenchPixels(2), top = (brand.Height - side) / 2;
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var path = new[] { new Point(left, top + side / 4), new Point(left + side / 2, top),
                    new Point(left + side, top + side / 4), new Point(left + side, top + 3 * side / 4),
                    new Point(left + side / 2, top + side), new Point(left, top + 3 * side / 4) };
                var center = new Point(left + side / 2, top + side / 2);
                using (var fill = new LinearGradientBrush(new Rectangle(left, top, side, side),
                    _p.GradientEnd, _p.CommandFill, 46f)) g.FillPolygon(fill, path);
                using (var shadow = new SolidBrush(Color.FromArgb(120, _p.RailSurface)))
                    g.FillPolygon(shadow, new[] { path[0], center, path[4], path[5] });
                using (var line = new Pen(_p.IsLight ? _p.TextDim : _p.Text, Math.Max(1, WorkbenchPixels(1))))
                {
                    g.DrawPolygon(line, path);
                    g.DrawLines(line, new[] { path[0], center, path[2] });
                    g.DrawLine(line, center, path[4]);
                }
            };
            var expand = Button("", () => SetNavigationPreference(!NavigationExpanded), false, 38);
            expand.Name = "engineering-navigation-toggle";
            expand.WorkspaceIconId = "menu";
            _navigationToggle = expand;
            var projectLabel = TextLabel("当前项目", 9, false, _p.TextDim);
            projectLabel.TextAlign = ContentAlignment.MiddleLeft;
            header.Paint += delegate(object sender, PaintEventArgs e)
            { using (var line = new Pen(_p.Line)) e.Graphics.DrawLine(line, 0, header.Height - 1, header.Width, header.Height - 1); };

            _projectPicker = new ProjectPicker() { Name = "active-project", Palette = _p, AccessibleName = "当前工程项目" };
            _projectPicker.SelectedIndexChanged += delegate
            {
                if (_updatingPicker || _projectPicker.SelectedIndex < 0 || _projectPicker.SelectedIndex >= _projectPicker.Inner.Items.Count) return;
                try { _projects.SetCurrent(_projectPicker.ProjectId); }
                catch (Exception error) { RefreshProjectPicker(); _status.Text = "无法切换项目：" + error.Message; }
            };

            _mode = new DarkSelect(new[] { "工程设计模式", "现场调试模式", "验证测试模式", "项目管理模式" })
                { Name = "engineering-mode", Palette = _p, AccessibleName = "工程工作模式" };
            _mode.SelectedIndex = Math.Max(0, Math.Min(3, _store.Settings.EngineeringMode));
            _mode.SelectedIndexChanged += delegate
            {
                _store.Settings.EngineeringMode = _mode.SelectedIndex;
                _store.SaveSettingsOnly();
                Navigate(new[] { "tia", "incidents", "validation", "projects" }[_mode.SelectedIndex]);
            };

            _globalSearch = Input("搜索工程资料", 290);
            _globalSearch.Name = "engineering-global-search";
            _globalSearch.Inner.AccessibleName = "搜索工程资料（Ctrl+Shift+F）";
            _globalSearch.UseDrawnPlaceholder = true;
            _globalSearch.KeyPressed += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                OpenProjectSearch(_globalSearch.Text);
            };
            var searchButton = Button("搜索", () => OpenProjectSearch(null), false, 68);
            searchButton.Name = "engineering-global-search-open";
            searchButton.AccessibleName = "搜索工程资料（Ctrl+Shift+F）";
            _railTips.SetToolTip(searchButton, searchButton.AccessibleName);
            _railTips.SetToolTip(_globalSearch.Inner, _globalSearch.Inner.AccessibleName);
            var commands = Button("命令  Ctrl+K", delegate
            {
                var main = FindForm() as MainForm;
                if (main != null) main.ShowCommandPalette();
            }, false, 116);
            commands.Name = "workspace-commands";
            commands.AccessibleName = "全局命令 Ctrl+K";
            DarkButton more = null;
            more = Button("工具", () => ShowMore(more), false, 68);
            more.Name = "engineering-more";
            more.AccessibleName = "常用工具";
            header.Controls.AddRange(new Control[] { expand, brand, projectLabel, _projectPicker, _globalSearch, searchButton, _mode, commands, more });
            for (int i = 0; i < header.Controls.Count; i++) header.Controls[i].TabIndex = i;
            Action layout = delegate
            {
                int width = header.ClientSize.Width;
                if (width == 0) return;
                int dpi = Views.TiaWorkbenchStyle.LogicalDpi(header);
                Func<int, int> px = value => value * dpi / 96;
                int top = px(9), height = px(36), gap = px(8);
                int right = width - px(12);
                bool narrow = width < px(780);
                more.SetBounds(right - px(66), top, px(66), height);
                commands.Text = narrow ? "命令" : "命令  Ctrl+K";
                int commandWidth = px(narrow ? 64 : 116);
                commands.SetBounds(more.Left - gap - commandWidth, top, commandWidth, height);
                int modeWidth = Math.Max(px(narrow ? 116 : 151), _mode.MeasureItemsWidth());
                expand.SetBounds(px(10), top, px(40), height);
                brand.Visible = !narrow;
                brand.Padding = new Padding(px(35), 0, 0, 0);
                int brandWidth = TextRenderer.MeasureText(brand.Text, brand.Font).Width + brand.Padding.Left + px(10);
                brand.SetBounds(expand.Right + gap, top, brandWidth, height);
                int left = (narrow ? expand.Right : brand.Right) + gap;
                bool labelFits = width >= px(1090);
                projectLabel.Visible = labelFits;
                if (labelFits)
                {
                    projectLabel.SetBounds(left, top, TextRenderer.MeasureText(projectLabel.Text, projectLabel.Font).Width, height);
                    left = projectLabel.Right + gap / 2;
                }
                int searchWidth = px(70);
                int inlinePickerWidth = commands.Left - modeWidth - searchWidth - 3 * gap - left;
                bool twoRows = narrow && inlinePickerWidth < px(170);
                header.Height = px(twoRows ? 98 : 54);
                _projectPicker.TabIndex = twoRows ? 9 : 3;
                _mode.TabIndex = twoRows ? 10 : 6;
                int secondTop = top + height + gap;
                _mode.SetBounds((twoRows ? right : commands.Left - gap) - modeWidth, twoRows ? secondTop : top, modeWidth, height);
                int pickerLeft = twoRows ? expand.Left : left;
                int room = Math.Max(0, _mode.Left - gap - pickerLeft);
                bool showField = !twoRows && room >= px(415);
                _globalSearch.Visible = showField;
                searchButton.Visible = !showField;
                if (showField)
                {
                    int pickerWidth = Math.Min(px(410), Math.Max(px(260), room * 5 / 9));
                    _projectPicker.SetBounds(pickerLeft, top, pickerWidth, height);
                    _globalSearch.SetBounds(_projectPicker.Right + gap, top, room - pickerWidth - gap, height);
                }
                else
                {
                    int searchRight = twoRows ? commands.Left - gap : _mode.Left - gap;
                    searchButton.SetBounds(searchRight - searchWidth, top, searchWidth, height);
                    _projectPicker.SetBounds(pickerLeft, twoRows ? secondTop : top,
                        twoRows ? room : Math.Max(0, room - searchWidth - gap), height);
                }
            };
            header.SizeChanged += delegate { layout(); };

            _rail = new Panel { Name = "engineering-navigation", TabIndex = 1, Dock = DockStyle.Left, BackColor = _p.RailSurface, AutoScroll = true };
            _railBody = new Panel { Dock = DockStyle.Top, BackColor = _p.RailSurface, Margin = Padding.Empty };
            _railBody.Paint += delegate(object sender, PaintEventArgs e)
            {
                if (_railBody.Width < 2 || _railBody.Height < 2 || SystemInformation.HighContrast) return;
                using (var tint = new LinearGradientBrush(_railBody.ClientRectangle,
                    UiKit.Mix(_p.RailSurface, _p.CommandFill, .11), _p.RailSurface, 90f))
                    e.Graphics.FillRectangle(tint, e.ClipRectangle);
                using (var rim = new Pen(_p.GlassEdge)) e.Graphics.DrawLine(rim, _railBody.Width - 1, 0, _railBody.Width - 1, _railBody.Height);
            };
            _rail.Controls.Add(_railBody);
            foreach (int i in Enumerable.Range(0, EngineeringNavigation.Modules.GetLength(0)))
            {
                string id = EngineeringNavigation.Modules[i, 0];
                string title = EngineeringNavigation.Modules[i, 1];
                string group = EngineeringNavigation.Modules[i, 3];
                if (group.Length > 0)
                {
                    var section = TextLabel(group, 9, true, _p.RailHint);
                    section.TextAlign = ContentAlignment.MiddleLeft;
                    section.Name = "nav-group-" + id;
                    _navGroups.Add(id, section);
                    _railBody.Controls.Add(section);
                }
                var button = Button(title, () => Navigate(id));
                button.Font = FontOf(10);
                button.Name = "nav-" + id;
                button.TabIndex = i;
                button.AccessibleName = title;
                button.Navigation = true;
                button.BackColor = Color.Transparent;
                button.ShortNavigationText = EngineeringNavigation.Modules[i, 2];
                button.WorkspaceIconId = id;
                button.PreviewKeyDown += delegate(object sender, PreviewKeyDownEventArgs e)
                { if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up || e.KeyCode == Keys.Home || e.KeyCode == Keys.End) e.IsInputKey = true; };
                button.KeyDown += MoveNavigationFocus;
                _railTips.SetToolTip(button, title);
                _railBody.Controls.Add(button);
                _nav[id] = button;
            }
            _railBody.SizeChanged += delegate { UpdateNavigationRail(); };
            _rail.SizeChanged += delegate { UpdateNavigationRail(); };
            _subnav = Toolbar();
            _subnav.Height = WorkbenchPixels(37);
            _subnav.Padding = new Padding(WorkbenchPixels(16), 0, 0, 0);
            _subnav.Name = "engineering-secondary-nav";
            _subnav.TabIndex = 0;
            var outer = new Panel { TabIndex = 2, Dock = DockStyle.Fill, BackColor = _p.Bg };
            _content = new Panel { TabIndex = 1, Dock = DockStyle.Fill, BackColor = _p.Bg };
            outer.Controls.Add(_content);
            outer.Controls.Add(_subnav);
            _status = TextLabel("", 9, false, _p.TextDim);
            _status.Dock = DockStyle.Bottom;
            _status.Height = WorkbenchPixels(26);
            _status.Padding = new Padding(WorkbenchPixels(12), WorkbenchPixels(3), 0, 0);
            Controls.Add(outer);
            Controls.Add(_rail);
            Controls.Add(_status);
            Controls.Add(header);
            SizeChanged += delegate { UpdateNavigationRail(); };
            HandleCreated += delegate { layout(); UpdateNavigationRail(); };
            UpdateNavigationRail();
            layout();
            RefreshStatus();
        }

        internal void FocusGlobalSearch()
        {
            if (!_globalSearch.Visible) { OpenProjectSearch(null); return; }
            _globalSearch.Inner.Focus();
            _globalSearch.Inner.SelectAll();
        }

        private void OpenProjectSearch(string query)
        {
            if (_current != "search") Navigate("search");
            Views.ViewBase service;
            if (!_serviceViews.TryGetValue("search", out service)) return;
            var search = (Views.SearchView)service;
            var scope = _projects.Context;
            search.SearchEntireProject(query, scope);
            search.FocusQuery();
        }

        private void RefreshProjectPicker()
        {
            if (_projectPicker == null) return;
            var projects = _projects.Items;
            var current = CurrentProject();
            _updatingPicker = true;
            try
            {
                _projectPicker.RefreshProjects(projects, current);
                _railTips.SetToolTip(_projectPicker, _projectPicker.AccessibleDescription);
            }
            finally { _updatingPicker = false; }
        }

        private void BuildSecondaryNavigation(string page)
        {
            var group = EngineeringNavigation.Secondary.FirstOrDefault(section => section[0] == EngineeringNavigation.ParentOf(page));
            bool restoreFocus = _subnav.ContainsFocus;
            Control selected = null;
            _subnav.SuspendLayout();
            // A key or mouse activation must not dispose the originating tab in its own event handler.
            bool reuse = group != null && _subnav.Controls.Count == group.Length / 2 &&
                _subnav.Controls[0].Name == "section-" + group[0];
            if (!reuse)
                while (_subnav.Controls.Count > 0) _subnav.Controls[0].Dispose();
            _subnav.Visible = group != null;
            if (group != null)
            {
                for (int i = 0; i < group.Length; i += 2)
                {
                    string id = group[i];
                    var button = reuse ? (DarkButton)_subnav.Controls[i / 2] : Button(group[i + 1], () => Navigate(id));
                    if (!reuse)
                    {
                        button.Name = "section-" + id;
                        button.SectionTab = true;
                        button.TabIndex = i / 2;
                        button.Margin = new Padding(0, 0, WorkbenchPixels(4), 0);
                        _subnav.Controls.Add(button);
                    }
                    button.Primary = id == page;
                    button.Font = FontOf(9.5f, id == page);
                    button.Width = TextRenderer.MeasureText(button.Text, button.Font).Width + WorkbenchPixels(24);
                    button.Invalidate();
                    if (id == page) selected = button;
                }
            }
            _subnav.ResumeLayout();
            if (restoreFocus && selected != null) selected.Focus();
        }

        public void Navigate(string page)
        {
            if (page == "calculator") { OpenEngineeringTool(ToolSection.Range); return; }
            if (page == "tool-workspace") { OpenEngineeringTool(ToolSection.Plc); return; }
            if (!ReferencePages.Contains(page) && !EngineeringNavigation.Secondary.Any(group => group.Contains(page)) &&
                !new[] { "operations", "mission", "history", "weather" }.Contains(page))
            { ShowLegacy(page); return; }
            if (!_pages.ContainsKey(page))
            {
                Control control;
                switch (page)
                {
                    case "home": control = BuildEngineeringDashboard(); break;
                    case "operations": control = BuildOperationsDesk(); break;
                    case "mission": control = BuildMissionHome(); break;
                    case "desktop": control = BuildDesktopPage(); break;
                    case "history": control = BuildHistoryPage(); break;
                    case "projects": control = BuildPortfolio(); break;
                    case "project-detail": control = BuildProjectWorkspace(); break;
                    case "project-context": control = BuildProjectContext(); break;
                    case "validation": control = BuildValidationCenter(); break;
                    case "dcs": control = BuildDcsStudio(); break;
                    case "engineering": control = BuildToolStudio(); break;
                    case "tia": case "settings": case "library": case "filehistory": case "mcp": control = _legacyFactory(page); break;
                    case "tasks": control = BuildTasks(); break;
                    case "incidents": control = BuildIncidents(); break;
                    case "weather": control = BuildWeather(); break;
                    case "mobile": control = BuildMobile(); break;
                    default: control = BuildServicePage(page); break;
                }
                if (control == null) { _status.Text = "无法打开 " + EngineeringNavigation.Title(page); return; }
                control.Name = "page-" + page;
                // Give nested scrolling panels a viewport before WinForms creates their handles.
                control.Size = _content.ClientSize;
                control.Dock = DockStyle.Fill;
                _pages[page] = control;
                _content.Controls.Add(control);
            }
            if (_current != page || _subnav.Controls.Count == 0) BuildSecondaryNavigation(page);
            _current = page;
            foreach (var item in _pages) item.Value.Visible = item.Key == page;
            _pages[page].BringToFront();
            string parent = EngineeringNavigation.ParentOf(page);
            foreach (var item in _nav)
            {
                item.Value.Primary = item.Key == parent;
                item.Value.AccessibleDescription = item.Value.Primary ? "当前模块" : "";
                item.Value.Invalidate();
            }
            Action reload;
            if (_reload.TryGetValue(page, out reload)) reload();
            var view = _pages[page] as Views.ViewBase;
            if (view != null) view.Activate();
            RefreshStatus();
            if (PageChanged != null) PageChanged(page);
        }

        private bool NavigationExpanded
        {
            get { return _store.Settings.EngineeringNavExpanded ?? ClientSize.Width >= WorkbenchPixels(1170); }
        }

        private void SetNavigationPreference(bool? expanded)
        {
            _store.Settings.EngineeringNavExpanded = expanded;
            _store.SaveSettingsOnly();
            UpdateNavigationRail();
        }

        private void MoveNavigationFocus(object sender, KeyEventArgs e)
        {
            var button = (DarkButton)sender;
            int index = button.TabIndex;
            switch (e.KeyCode)
            {
                case Keys.Up: index--; break;
                case Keys.Down: index++; break;
                case Keys.Home: index = 0; break;
                case Keys.End: index = ReferencePages.Length - 1; break;
                default: return;
            }
            var target = _nav[ReferencePages[Math.Max(0, Math.Min(ReferencePages.Length - 1, index))]];
            target.Focus();
            _rail.ScrollControlIntoView(target);
            e.SuppressKeyPress = true;
        }

        private void UpdateNavigationRail()
        {
            if (_layingOutRail || _nav.Count != ReferencePages.Length) return;
            _layingOutRail = true;
            _rail.SuspendLayout();
            try
            {
                bool expanded = NavigationExpanded;
                _navigationToggle.AccessibleName = expanded ? "收起主导航" : "展开主导航";
                _railTips.SetToolTip(_navigationToggle, _navigationToggle.AccessibleName);
                int inset = WorkbenchPixels(6);
                bool showHeadings = expanded && _rail.ClientSize.Height >= WorkbenchPixels(555);
                var navFont = FontOf(expanded ? 10 : 9.5f);
                int minStep = Math.Max(WorkbenchPixels(26), navFont.Height + WorkbenchPixels(6));
                int buttonsHeight = minStep * _nav.Count + inset * 2;
                int gapBudget = Math.Max(0, _rail.ClientSize.Height - buttonsHeight) / Math.Max(1, _navGroups.Count);
                int groupHeight = showHeadings ? WorkbenchPixels(26) : Math.Min(WorkbenchPixels(5), gapBudget);
                int minHeight = buttonsHeight + groupHeight * _navGroups.Count;
                bool needsScroll = _rail.ClientSize.Height < minHeight;
                _rail.AutoScrollMinSize = needsScroll ? new Size(0, minHeight) : Size.Empty;
                _rail.AutoScroll = needsScroll;
                int railWidth = WorkbenchPixels(expanded ? 184 : 94);
                _rail.Width = railWidth + (needsScroll ? SystemInformation.VerticalScrollBarWidth : 0);
                int width = railWidth - 2 * inset;
                int step = Math.Max(minStep, Math.Min(WorkbenchPixels(expanded ? 46 : 62),
                    (_rail.ClientSize.Height - 2 * inset - groupHeight * _navGroups.Count) / _nav.Count));
                int top = inset;
                foreach (var id in ReferencePages)
                {
                    Label group;
                    if (_navGroups.TryGetValue(id, out group))
                    {
                        group.Visible = showHeadings;
                        group.SetBounds(inset + WorkbenchPixels(11), top, Math.Max(1, width - WorkbenchPixels(11)), groupHeight);
                        top += groupHeight;
                    }
                    var button = _nav[id];
                    button.CompactNavigation = !expanded;
                    button.Font = navFont;
                    button.SetBounds(inset, top, width, step - WorkbenchPixels(2));
                    button.Invalidate();
                    top += step;
                }
                _railBody.Height = Math.Max(_rail.ClientSize.Height, top + inset);
            }
            finally
            {
                _rail.ResumeLayout();
                _layingOutRail = false;
            }
        }

        internal bool InvalidateProjectTia()
        {
            Control view;
            if (!_pages.TryGetValue("tia", out view)) return false;
            _pages.Remove("tia");
            view.Dispose();
            return _current == "tia" && Visible;
        }

        internal void SetProjectContext(ProjectContext context)
        {
            if (_syncToolProject != null) _syncToolProject();
            Views.ViewBase service;
            if (_serviceViews.TryGetValue("search", out service)) ((Views.SearchView)service).SetProjectContext(context);
            _globalSearch.Text = "";
            if (_current == "search")
            {
                Action searchReload;
                if (_reload.TryGetValue("search", out searchReload)) searchReload();
            }
            Control view;
            if (_pages.TryGetValue("mcp", out view)) ((Views.McpCenterView)view).ProjectChanged();
            DataChanged();
        }

        private string CloudSyncSummary
        {
            get
            {
                if (AiEnvironment.Local) return "已暂停";
                if (_cloud.Syncing) return "同步中";
                return _cloud.Connected ? "已同步" : "未连接";
            }
        }

        private string CloudSyncLabel
        {
            get
            {
                string summary = CloudSyncSummary;
                return summary == "同步中" ? "云同步中" : "云同步" + summary;
            }
        }

        public void RefreshStatus()
        {
            if (_status == null) return;
            RefreshProjectPicker();
            var scope = _projects.Context;
            if (_current == "home") RefreshDashboardServices(scope);
            if (_current == "mission") RefreshDashboardCounts();
            int unread = _notifications == null ? 0 : _notifications.UnreadCount;
            if (_dashboardNotifications != null)
                _dashboardNotifications.Text = unread == 0 ? "通知" : "通知 " + unread;
            int open = _store.Tasks.Count(task => !task.Done && (scope == null || scope.IncludesTask(task)));
            int issues = _sync.Incidents.Count(item => item.Status != "closed" && (scope == null || item.ProjectId == scope.Id));
            if (!string.IsNullOrWhiteSpace(_projects.RecoveryNotice))
                _railTips.SetToolTip(_status, _projects.RecoveryNotice);
            _status.Text = (_projects.RecoveryNotice == null ? "" : "工程配置恢复提示 · ") +
                (scope == null ? "全局工具" : scope.Name) + "   ·   " + (unread == 0 ? "" : unread + " 条未读通知   ·   ")
                + open + " 项待办   ·   " + issues + " 项未关闭事件   ·   "
                + CloudSyncLabel + (_sync.Running ? " · 局域网同步运行中" : "") + "   ·   Ctrl+K";
        }

        internal void ShowActionStatus(string message)
        {
            if (_status != null) _status.Text = message;
        }

        public void RefreshData(){DataChanged();}
        public void RefreshCurrentPage(){Action reload;if(_reload.TryGetValue(_current,out reload))reload();RefreshStatus();}
        public void ApplyWorkspacePalette(Palette palette)
        {
            var previous=_p;_p=palette;
            Action<Control> apply=null;apply=control=>{var calendar=control as Views.TaskMonthCalendar;if(calendar!=null)calendar.Palette=palette;var workflowGraph=control as Views.WorkflowGraphControl;if(workflowGraph!=null)workflowGraph.ApplyPalette(palette);var validationFlow=control as Views.ValidationFlowControl;if(validationFlow!=null)validationFlow.ApplyPalette(palette);var dataGrid=control as DataGridView;if(dataGrid!=null){dataGrid.BackgroundColor=palette.CardBg;dataGrid.GridColor=palette.Line;dataGrid.DefaultCellStyle.BackColor=palette.CardBg;dataGrid.DefaultCellStyle.ForeColor=palette.Text;dataGrid.DefaultCellStyle.SelectionBackColor=palette.Hover;dataGrid.DefaultCellStyle.SelectionForeColor=palette.Text;dataGrid.ColumnHeadersDefaultCellStyle.BackColor=palette.HeaderBg;dataGrid.ColumnHeadersDefaultCellStyle.ForeColor=palette.TextDim;}var health=control as ReferenceProjectHealth;if(health!=null)health.ApplyPalette(palette);var preview=control as PreviewPanel;if(preview!=null)preview.ApplyPalette(palette);var card=control as ReferenceCard;if(card!=null)card.ApplyPalette(palette);var view=control as Views.ViewBase;if(view!=null)view.ApplyPalette(palette);var button=control as DarkButton;if(button!=null)button.ApplyPalette(palette);var input=control as DarkInput;if(input!=null)input.ApplyPalette(palette);var list=control as DarkList;if(list!=null)list.ApplyPalette(palette);var select=control as DarkSelect;if(select!=null)select.Palette=palette;
                if(control.BackColor==previous.Bg)control.BackColor=palette.Bg;else if(control.BackColor==previous.HeaderBg)control.BackColor=palette.HeaderBg;else if(control.BackColor==previous.CardBg)control.BackColor=palette.CardBg;else if(control.BackColor==previous.PanelAlt)control.BackColor=palette.PanelAlt;
                else if (control.BackColor == Color.FromArgb(192, previous.Bg)) control.BackColor = Color.FromArgb(192, palette.Bg);
                else if (control.BackColor == Color.FromArgb(211, previous.PanelAlt)) control.BackColor = Color.FromArgb(211, palette.PanelAlt);
                if(control.ForeColor==previous.Text)control.ForeColor=palette.Text;else if(control.ForeColor==previous.TextDim)control.ForeColor=palette.TextDim;else if(control.ForeColor==previous.Accent)control.ForeColor=palette.Accent;
                foreach(Control child in control.Controls)apply(child);control.Invalidate();};apply(this);
            _rail.BackColor = _railBody.BackColor = palette.RailSurface;
            foreach (var heading in _navGroups.Values) heading.ForeColor = palette.RailHint;
        }
        private void DataChanged(){if(IsDisposed)return;if(InvokeRequired){try{BeginInvoke(new Action(DataChanged));}catch (Exception ex) { AppLog.Write("warn", "silent", "ReferenceWorkspace.cs " + ex.Message); }return;}RefreshStatus();Action reload;if(new[]{"home","operations","mission","projects","project-detail","project-context","tasks","incidents","validation","dcs"}.Contains(_current)&&_reload.TryGetValue(_current,out reload))reload();}
        private void CloudChanged()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke(new Action(CloudChanged)); } catch (InvalidOperationException ex) { AppLog.Write("warn", "silent", "ReferenceWorkspace.cs " + ex.Message); } return; }
            RefreshStatus();
            Action reload;
            if ((_current == "mobile" || _current == "operations") && _reload.TryGetValue(_current, out reload)) reload();
        }
        private void ShowMore(Control anchor)
        {
            var menu = MenuBuilder.Create(_p);
            menu.Name = "engineering-tools-menu";
            var autoNavigation = MenuBuilder.Item("导航随窗口宽度调整", () => SetNavigationPreference(null));
            autoNavigation.Name = "navigation-automatic";
            autoNavigation.Checked = !_store.Settings.EngineeringNavExpanded.HasValue;
            menu.Items.Add(autoNavigation);
            menu.Items.Add(new ToolStripSeparator());
            foreach (var entry in new[] { new[] { "工程软件启动台", "operations" }, new[] { "经典项目总览", "mission" }, new[] { "工程计算", "engineering" },
                new[] { "任务", "tasks" }, new[] { "工作记录", "history" }, new[] { "天气与时间", "weather" } })
            {
                var id = entry[1];
                menu.Items.Add(MenuBuilder.Item(entry[0], () => Navigate(id)));
            }
            foreach (var entry in new[] { new[] { "系统监控", "monitor" }, new[] { "剪贴板", "clipboard" },
                new[] { "通知中心", "notifications" }, new[] { "磁盘分析", "disk" } })
            {
                var id = entry[1];
                menu.Items.Add(MenuBuilder.Item(entry[0], () => ShowLegacy(id)));
            }
            menu.Items.Add(MenuBuilder.Item("切换经典模式", () => { if (ClassicRequested != null) ClassicRequested(); }));
            menu.Closed += delegate { BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        internal void ShowLegacy(string name, Action<Control> configure = null)
        {
            if (name == "projects") { Navigate("projects"); return; }
            string title = name == "notifications" ? "通知中心" : name;
            using(var dialog=new Form{Name=name+"-dialog",Text="DeskBox · "+title,StartPosition=FormStartPosition.CenterParent,Size=new Size(1120,760),BackColor=_p.Bg})
            {var view=_legacyFactory(name);if(view==null)return;view.Dock=DockStyle.Fill;dialog.Controls.Add(view);var baseView=view as Views.ViewBase;if(baseView!=null){baseView.ApplyPalette(_p);baseView.Activate();}if(configure!=null)configure(view);dialog.ShowDialog(this);}DataChanged();
        }
        private void OpenPath(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) { ShowActionStatus("路径已不存在：" + path); return; }
            string error;
            if (!Win32.TryOpenPath(path, out error)) { ShowActionStatus("打开失败 · " + error); return; }
            if (File.Exists(path)) _library.Touch(path);
            ShowActionStatus("已请求打开 " + Path.GetFileName(path));
        }
        private EngineerWorkspace CurrentProject(){return _projects.Current;}
        private void ShowProject(EngineerWorkspace project){_projects.SetCurrent(project.Id);Navigate("project-detail");}
        protected override void Dispose(bool disposing){if(disposing){_projects.Changed-=DataChanged;_sync.Changed-=DataChanged;_cloud.Changed-=CloudChanged;_railTips.Dispose();}base.Dispose(disposing);if(disposing){if(_factory!=null)_factory.Dispose();foreach(var font in _fonts)font.Dispose();}}
    }

    internal class ReferenceCard : Panel
    {
        private Palette _palette;
        public void ApplyPalette(Palette palette){_palette=palette;BackColor=palette.CardBg;Invalidate();}
        public ReferenceCard(Palette palette){_palette=palette;BackColor=palette.CardBg;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);}
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            if (_palette.IsCyber)
            {
                // Keep the interior opaque to match child controls. Only the rim catches the gradient.
                g.Clear(_palette.Bg);
                using (var path = Palette.RoundedRect(bounds, DesignTokens.RadiusLarge))
                using (var fill = new SolidBrush(_palette.CardBg))
                using (var rim = new LinearGradientBrush(bounds, _palette.GlassEdge,
                    UiKit.Mix(_palette.Line, _palette.GradientEnd, .18), 35f))
                using (var pen = new Pen(rim))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }
            }
            else Palette.DrawRounded(g, _palette.Line, bounds, 12, 1);
            base.OnPaint(e);
        }
    }
}
