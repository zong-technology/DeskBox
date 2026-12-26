using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using DeskBox.Ai;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Domain;

namespace DeskBox.UI.Views
{
    /// <summary>AI&SI 对话界面：会话管理、流式消息、Markdown 渲染、参数栏。</summary>
    public class ChatView : ViewBase
    {
        private ChatService _chat;
        private ProviderStore _providers;

        private DarkList _sessions;
        private MessageBoard _board;
        private DarkInput _input, _modelInput, _maxTokens;
        private DarkSelect _providerSel, _tempSel, _modeSel;
        private bool _loadingProviders;
        private DarkButton _btnNew, _btnSend, _btnStop, _btnRegen, _btnCopy, _btnClear, _btnParams;
        private Panel _params;
        private Label _status, _ctxInfo;
        private bool _paramsOpen = true;
        private ChatMessage _pendingDelta;
        private System.Windows.Forms.Timer _streamUi;
        private Label _execution, _referenceContextTitle, _receiptTitle;
        private Panel _referenceStatusBar, _referenceRight, _composer;
        private DarkList _referenceFiles;
        private string _displayedSessionId;
        private string _displayedProjectId;
        private readonly Dictionary<string, string> _sessionDrafts = new Dictionary<string, string>();
        private DarkButton _coreStop;
        private Panel _referenceToolbar, _sessionHost, _composerFooter, _actionGap, _chatCenter;
        private Label _sessionCaption, _conversationCaption, _composerTitle;
        private DarkButton _referenceAttach, _referenceModel;
        private DarkInput _sessionSearch;
        private DarkSelect _intentSelect;
        private Panel _composeHeader;
        private TextBox _modelStatus, _referenceContext, _referenceStatus;
        private TextBox _receipt;
        private DarkButton _toolsAndPermissions;
        private CheckBox _analyzeAttachments;
        private DarkButton _clearFiles;
        private AgentTask _archivedTask, _displayedTask;
        private string _receiptKey, _attachmentNotice;
        private bool _receiptUnavailable;
        private bool? _showHistory;
        private bool _showContext = true;
        private int _historyWidth, _contextWidth;
        private Splitter _historyDivider, _contextDivider;

        public event EventHandler SettingsRequested;

        public ChatView(Store store) : base(store, "AI&SI AI", "多轮对话、流式输出、可随时停止；未配置服务商时请先到设置中添加")
        {
            Build();
            _streamUi = new System.Windows.Forms.Timer { Interval = 80 };
            _streamUi.Tick += delegate { FlushStreaming(); };
            _streamUi.Start();
        }

        public void SetServices(ChatService chat, ProviderStore providers)
        {
            if (_chat != null)
            {
                _chat.Changed -= OnChatChanged;
                _chat.MessageDelta -= OnDelta;
                _chat.StatusChanged -= OnStatus;
            }
            _chat = chat;
            _providers = providers;
            if (_chat != null)
            {
                _chat.PermissionRoots = DeskBox.UI.TrustedRoots.Load;
                _chat.FileAccessEnabled = delegate { return Store.Settings.AiFileAccess; };
                _chat.RefreshPermissions();
                _chat.ConfirmTool = delegate(string toolName, string detail)
                {
                    return DeskBox.UI.ToolConfirm.Ask(this, toolName, detail, Palette);
                };
            }
            if (_chat != null)
            {
                _chat.Changed += OnChatChanged;
                _chat.MessageDelta += OnDelta;
                _chat.StatusChanged += OnStatus;
            }
            Reload();
        }

        // ---------------- UI ----------------

        private void Build()
        {
            var top = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Palette.Bg };
            _referenceToolbar=top;
            _btnNew = new DarkButton("＋ 新对话") { Left = 0, Top = 2, Width = 92 };
            _btnNew.Click += delegate { if (_chat != null) { _chat.NewSession(); ReloadSessionList(); } };
            _btnStop = new DarkButton("停止") { Left = 100, Top = 2, Width = 64 };
            _btnStop.Click += delegate { if (_chat != null) _chat.Cancel(); };
            _btnRegen = new DarkButton("重新生成") { Left = 172, Top = 2, Width = 84 };
            _btnRegen.Click += delegate { if (_chat != null) _chat.Regenerate(); };
            _btnCopy = new DarkButton("复制回复") { Left = 264, Top = 2, Width = 84 };
            _btnCopy.Click += delegate { CopyLast(); };
            _btnClear = new DarkButton("清空会话") { Left = 356, Top = 2, Width = 84 };
            _btnClear.Click += delegate { ClearSession(); };
            _btnParams = new DarkButton("参数栏") { Left = 448, Top = 2, Width = 70 };
            _btnParams.Click += delegate { ToggleParams(); };

            _providerSel = new DarkSelect(new string[0]) { Left = 526, Top = 2, Width = 180 };
            _providerSel.Palette = Palette;
            _providerSel.SelectedIndexChanged += delegate { if (!_loadingProviders) ApplyProviderSelection(); };

            _modelInput = new DarkInput { Left = 714, Top = 2, Width = 200, Placeholder = "模型名，如 deepseek-chat" };
            _modelInput.Palette = Palette;
            _modelInput.KeyPressed += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) ApplyProviderSelection(); };

            _status = new Label
            {
                Left = 926, Top = 8, AutoSize = true, ForeColor = Palette.TextFaint,
                Font = new Font("Microsoft YaHei UI", 8.5F), BackColor = Palette.Bg, Text = ""
            };
            top.Controls.AddRange(new Control[] { _btnNew, _btnStop, _btnRegen, _btnCopy, _btnClear, _btnParams, _providerSel, _modelInput, _status });

            // 会话列表
            var left = new Panel { Dock = DockStyle.Left, Width = 220, BackColor = Palette.Bg, Padding = new Padding(0, 4, 6, 0) };
            _sessionHost=left;
            _sessionSearch=new DarkInput{Dock=DockStyle.Top,Height=36,Palette=Palette,Placeholder="搜索历史会话"};_sessionSearch.Inner.TextChanged+=delegate{ReloadSessionList();};
            var lblS = new Label
            {
                Text = "会话", Dock = DockStyle.Top, Height = 22, ForeColor = Palette.TextDim,
                BackColor = Palette.Bg, Font = new Font("Microsoft YaHei UI", 8.5F)
            };
            _sessionCaption = lblS;
            _sessions = new DarkList { Dock = DockStyle.Fill };
            _sessions.Palette = Palette;
            _sessions.SetColumns(new[] { "标题", "时间" }, new[] { 140, 56 });
            _sessions.RowActivated += delegate { SwitchSession(); };
            _sessions.RowContextMenu += delegate(object s, MouseEventArgs e) { ShowSessionMenu(e.Location); };
            var runs = new DarkButton("执行记录…") { Dock = DockStyle.Bottom, Height = 34, Palette = Palette,
                Name = "agent-tasks-open" };
            runs.Click += delegate
            {
                if (_chat == null) return;
                using (var panel = new AgentTasksForm(_chat)) panel.ShowDialog(this);
            };
            left.Controls.Add(runs);
            left.Controls.Add(_sessionSearch);
            left.Controls.Add(_sessions);
            left.Controls.Add(lblS);
            _sessions.BringToFront();

            // 右侧参数栏
            _params = new FlowLayoutPanel { Name = "ai-session-settings", Dock = DockStyle.Right, Width = 240,
                FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Palette.Bg, AutoScroll = true };
            BuildParams(_params);

            // 中间对话区
            var center = _chatCenter = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg };
            _board = new MessageBoard(Palette) { Name = "ai-message-board", Dock = DockStyle.Fill };
            _board.CopyRequested += delegate(string text) { CopyText(text); };

            var inputWrap = _composer = new Panel { Name = "ai-composer", Dock = DockStyle.Bottom, Height = 118,
                BackColor = Palette.Bg, Padding = new Padding(0, 6, 0, 0) };
            _input = new DarkInput { Dock = DockStyle.Fill, Placeholder = "输入消息，Enter 发送，Shift+Enter 换行" };
            _input.Palette = Palette;
            _input.Inner.Multiline = true;
            _input.Inner.Name = "ai-compose-input";
            _input.Inner.AccessibleName = "工程问题";
            _input.Inner.AccessibleDescription = "Enter 发送，Shift+Enter 换行";
            _input.Inner.AcceptsReturn = true;
            _input.Inner.ScrollBars = ScrollBars.Vertical;
            _input.Inner.Font = new Font("Microsoft YaHei UI", 9.5F);
            _input.KeyPressed += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    Send();
                }
            };
            var bottom = _composerFooter = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Palette.Bg };
            _ctxInfo = new Label
            {
                Left = 2, Top = 8, AutoSize = true, ForeColor = Palette.TextFaint,
                Font = new Font("Microsoft YaHei UI", 8.5F), BackColor = Palette.Bg, Text = ""
            };
            _btnSend = new DarkButton("发送") { Name = "ai-compose-send", Primary = true, Left = 0, Top = 3, Width = 88, Height = 28 };
            _btnSend.Click += delegate { Send(); };
            bottom.Controls.Add(_ctxInfo);
            bottom.Controls.Add(_btnSend);
            bottom.Resize += delegate { if (_composerTitle == null) _btnSend.Left = Math.Max(120, bottom.Width - 96); };

            inputWrap.Controls.Add(_input);
            inputWrap.Controls.Add(bottom);
            center.Controls.Add(_board);
            center.Controls.Add(inputWrap);

            Body.Controls.Add(center);
            Body.Controls.Add(_params);
            Body.Controls.Add(left);
            _execution = new Label { UseMnemonic = false, Dock = DockStyle.Top, Height = 34, Padding = new Padding(12, 7, 0, 0), ForeColor = Palette.Accent, BackColor = Palette.HeaderBg, Text = "AI&SI · 就绪，等待输入" };
            Body.Controls.Add(_execution);
            Body.Controls.Add(top);

            UpdateButtons();
        }

        private void BuildParams(Panel host)
        {
            Action<string, bool> caption = (text, heading) => host.Controls.Add(new Label
            {
                Text = text, AutoSize = true, UseMnemonic = false,
                ForeColor = heading ? Palette.TextDim : Palette.TextFaint, BackColor = Palette.Bg,
                Font = UiKit.CachedFont("Microsoft YaHei UI", 9F, heading ? FontStyle.Bold : FontStyle.Regular)
            });
            caption("工程上下文", true);
            _modeSel = new DarkSelect(new[] { "自动化系统", "Siemens PLC", "DCS / 过程控制", "CSV / 制药验证", "故障诊断", "通用工程" })
                { Palette = Palette, SelectedIndex = 0, AccessibleName = "工程上下文" };
            host.Controls.Add(_modeSel);
            caption("生成严谨度 / Temperature", false);
            _tempSel = new DarkSelect(new[] { "0.0 严谨", "0.3 保守", "0.7 平衡", "1.0 发散", "1.5 最大" })
                { Palette = Palette, SelectedIndex = 2, AccessibleName = "生成严谨度" };
            host.Controls.Add(_tempSel);
            caption("最大 Tokens（0=不限制）", false);
            _maxTokens = new DarkInput { Palette = Palette, Placeholder = "0", Text = "0" };
            _maxTokens.Inner.AccessibleName = "最大 Tokens，0 为不限制";
            host.Controls.Add(_maxTokens);
            var btnSettings = new DarkButton("AI 服务商设置…") { Palette = Palette };
            btnSettings.Click += delegate { var h = SettingsRequested; if (h != null) h(this, EventArgs.Empty); };
            host.Controls.Add(btnSettings);
            var hologram = new DarkButton("全息 AI 通话") { Palette = Palette };
            hologram.Click += delegate { var main = FindForm() as MainForm; if (main != null) main.ShowLiveVoice(); };
            host.Controls.Add(hologram);

            caption("工程快捷提示", true);
            var actions = new FlowLayoutPanel { Name = "ai-setting-actions", WrapContents = true };
            host.Controls.Add(actions);
            AddPromptButton(actions, "PLC 故障树", "请按“现象→可能原因→低风险检查→修复→回退验证”的结构分析以下 PLC 故障：");
            AddPromptButton(actions, "OQ 用例", "请为以下功能生成制药设备 OQ 测试用例，包含前置条件、步骤、预期结果、接受标准和证据：");
            AddPromptButton(actions, "联锁审查", "请审查以下报警/联锁逻辑，指出失效模式、旁路风险、复位条件和需要验证的边界：");
            AddPromptButton(actions, "SCL 审查", "请审查以下 Siemens SCL 代码，重点检查状态机、边沿、定时器、越界、故障安全和可测试性：");
            var attach = new DarkButton("添加文档") { Palette = Palette };
            attach.Click += delegate { AttachDocument(); };
            actions.Controls.Add(attach);
            var skills = new DarkButton("文档技能") { Palette = Palette };
            skills.Click += delegate { MessageBox.Show(this, DocumentSkills.Instructions + "\r\n运行环境：Python 3.12+；PDF/PyMuPDF，Excel/openpyxl。", "AI&SI 文档技能", MessageBoxButtons.OK, MessageBoxIcon.Information); };
            actions.Controls.Add(skills);
            caption("工程安全\r\n· AI 输出不是投产批准\r\n· 在线修改前先备份、差异审查和回退\r\n· GxP 结论需由批准流程确认\r\n· 本地文件操作需先授权目录\r\n· 4–20mA / S7 / Modbus 可调用确定性工具", false);
            host.SizeChanged += delegate { SizeParams(host, actions); };
            host.VisibleChanged += delegate { if (host.Visible) SizeParams(host, actions); };
            SizeParams(host, actions);
        }

        private void SizeParams(Panel host, FlowLayoutPanel actions)
        {
            int gap = Dpi.D(this, 4);
            int width = Math.Max(_modeSel.MeasureItemsWidth(), host.Width - SystemInformation.VerticalScrollBarWidth - 2 * gap);
            int height = Math.Max(Dpi.D(this, 30), _maxTokens.Inner.Font.Height + 2 * gap);
            host.SuspendLayout();
            actions.SuspendLayout();
            try
            {
                foreach (Control entry in host.Controls)
                {
                    entry.Margin = new Padding(gap, gap, gap, gap);
                    if (entry is Label) entry.MaximumSize = new Size(width, 0);
                    else entry.Size = new Size(width, height);
                }
                int widest = actions.Controls.Cast<Control>().Max(item => TextRenderer.MeasureText(item.Text, item.Font).Width);
                int columns = width >= 2 * (widest + 2 * gap) + gap ? 2 : 1;
                int itemWidth = (width - (columns - 1) * gap) / columns;
                for (int i = 0; i < actions.Controls.Count; i++)
                {
                    var item = actions.Controls[i];
                    item.Size = new Size(itemWidth, height);
                    item.Margin = new Padding(i % columns == 0 ? 0 : gap, 0, 0, gap);
                }
                actions.Height = ((actions.Controls.Count + columns - 1) / columns) * (height + gap);
            }
            finally { actions.ResumeLayout(); host.ResumeLayout(); }
        }

        public override void UseReferenceLayout()
        {
            base.UseReferenceLayout();
            if (_referenceContext != null) return;
            _referenceToolbar.Hide();
            _execution.Hide();
            _sessionHost.Show();

            _sessionCaption.Text = "会话历史";
            _sessionHost.Name = "ai-history-pane";
            _sessionCaption.Font = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.BodySm, FontStyle.Bold);
            _sessionSearch.Inner.AccessibleName = "搜索历史会话";
            _sessionSearch.UseDrawnPlaceholder = true;
            _sessionHost.BackColor = Palette.CardBg;
            _sessionCaption.BackColor = Palette.CardBg;
            _sessionCaption.ForeColor = Palette.Text;
            _sessions.InsetRows = true;
            _sessions.StackFirstTwoCells = true;
            _sessions.ShowHeader = false;
            _board.UseCardSurface = true;
            _conversationCaption = new Label { Dock = DockStyle.Top, UseMnemonic = false, AutoEllipsis = true,
                Font = _sessionCaption.Font, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Palette.Text };
            _chatCenter.Controls.Add(_conversationCaption);

            _input.Inner.Font = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.Body, FontStyle.Regular);
            _composeHeader = new Panel { Dock = DockStyle.Top, TabIndex = 0 };
            _composerTitle = new Label { Name = "ai-compose-title", ForeColor = Palette.Text,
                Text = "工程问题", Font = _sessionCaption.Font, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
            _intentSelect = new DarkSelect(new[] { "日常聊天", "资料分析", "任务执行" }) { Palette = Palette, Dock = DockStyle.Right,
                Name = "ai-interaction-mode" };
            _intentSelect.Inner.AccessibleName = "交互模式，日常聊天、资料分析或任务执行";
            _intentSelect.SelectedIndex = 0;
            _intentSelect.SelectedIndexChanged += delegate { _attachmentNotice = ""; RefreshEngineeringContext(); FocusInput(); };
            _composeHeader.Controls.Add(_composerTitle);
            _composeHeader.Controls.Add(_intentSelect);
            _composer.Controls.Add(_composeHeader);
            _composer.BackColor = Palette.CardBg;
            _composerFooter.BackColor = Palette.CardBg;
            var attach = _referenceAttach = new DarkButton("添加附件") { Name = "ai-compose-attach", Dock = DockStyle.Left, Palette = Palette, TabIndex = 0 };
            attach.Click += delegate { AttachDocument(); };
            var model = _referenceModel = new DarkButton("选择模型") { Name = "ai-compose-model", Dock = DockStyle.Left, TabIndex = 1,
                Palette = Palette, AccessibleName = "选择会话模型" };
            model.Click += delegate
            {
                var menu = MenuBuilder.Create(Palette);
                if (_providers != null)
                {
                    foreach (var service in _providers.Providers.Where(provider => provider.Enabled))
                    {
                        var selected = service;
                        var restricted = ModelRestriction(service, service.Model);
                        var item = MenuBuilder.Item(service.Name + " · " + service.Model +
                            (restricted.Length == 0 ? "" : " · " + restricted),
                            () => { if (_chat != null) _chat.SetProvider(selected.Id, selected.Model); });
                        item.Enabled = restricted.Length == 0;
                        var current = _chat == null ? null : _chat.ResolveProvider(_chat.Current);
                        item.Checked = current != null && current.Id == selected.Id;
                        menu.Items.Add(item);
                    }
                }
                menu.Items.Add(MenuBuilder.Item("AI 服务商设置", delegate
                { if (SettingsRequested != null) SettingsRequested(this, EventArgs.Empty); }));
                menu.Closed += delegate { BeginInvoke(new Action(menu.Dispose)); };
                bool above = _composer.Dock == DockStyle.Bottom;
                menu.Show(model, new Point(0, above ? -2 : model.Height),
                    above ? ToolStripDropDownDirection.AboveRight : ToolStripDropDownDirection.BelowRight);
            };
            _btnSend.Dock = DockStyle.Right;
            _btnSend.TabIndex = 2;
            _ctxInfo.AutoSize = false;
            _ctxInfo.Name = "ai-compose-shortcuts";
            _ctxInfo.AutoEllipsis = false;
            _ctxInfo.Dock = DockStyle.None;
            _ctxInfo.BackColor = Palette.CardBg;
            _ctxInfo.ForeColor = Palette.TextDim;
            _ctxInfo.Font = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.Caption, FontStyle.Regular);
            _ctxInfo.TextAlign = ContentAlignment.MiddleLeft;
            _ctxInfo.Text = "Enter 发送 · Shift+Enter 换行";
            _composerFooter.Controls.Clear();
            _actionGap = new Panel { Dock = DockStyle.Left, Width = 0 };
            _composerFooter.Controls.AddRange(new Control[] { _ctxInfo, _btnSend, model, _actionGap, attach });
            // A bottom-docked child cannot change its own height during its Resize
            // without leaving its bottom edge outside the parent's layout pass.
            _chatCenter.Resize += delegate { FitComposerHints(); };
            _input.TabIndex = 1;
            _composerFooter.TabIndex = 2;

            _referenceRight = new ReferenceCard(Palette) { Name = "ai-nova-panel", AccessibleName = "NOVA 工程上下文与执行回执",
                Dock = DockStyle.Right, Width = 265, Padding = new Padding(10) };
            _referenceContextTitle = new Label { Dock = DockStyle.Top, Text = "NOVA  ·  工程上下文", TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Palette.Text, Font = _sessionCaption.Font };
            _referenceContext = Readout("ai-project-context", "当前工程、模型权限和附件", DockStyle.Top, Palette.CardBg);
            _receiptTitle = new Label { Name = "ai-receipt-title", Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Palette.Text, Font = _sessionCaption.Font };
            _receiptTitle.Paint += delegate(object sender, PaintEventArgs args)
            {
                using (var line = new Pen(Palette.Line))
                    args.Graphics.DrawLine(line, 0, 0, _receiptTitle.Width, 0);
            };
            _receipt = new TextBox { Name = "ai-current-receipt", AccessibleName = "任务步骤与回执 ID", ReadOnly = true,
                Multiline = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
                Font = _ctxInfo.Font, BackColor = Palette.CardBg, ForeColor = Palette.Text };
            _receipt.Resize += delegate { SizeReadouts(); };
            _receipt.VisibleChanged += delegate { SizeReadouts(); };
            _toolsAndPermissions = new DarkButton("工具与授权") { Name = "ai-tool-permissions", Palette = Palette, Dock = DockStyle.Bottom };
            _toolsAndPermissions.Click += delegate { ShowToolPermissions(); };
            _analyzeAttachments = new CheckBox { Name = "ai-analyze-attachments", Dock = DockStyle.Top,
                Text = "用本机模型分析附件", ForeColor = Palette.Text, Font = _ctxInfo.Font, Visible = false };
            _analyzeAttachments.CheckedChanged += delegate { RefreshModelStatus(); };
            _clearFiles = new DarkButton("移除待发附件") { Name = "ai-clear-attachments", Palette = Palette, Dock = DockStyle.Top, Visible = false };
            _clearFiles.Click += delegate
            {
                if (_chat == null || _chat.Busy) return;
                _chat.ClearPendingFiles();
                _attachmentNotice = "";
                RefreshEngineeringContext();
                FocusInput();
            };
            _referenceFiles = new DarkList { Dock = DockStyle.Top, Height = 147, RowHeight = 42, Palette = Palette,
                CardSurface = true, InsetRows = true, ShowHeader = false, AutoFitColumns = true };
            _referenceFiles.SetColumns(new[] { "所选文件" }, new[] { 180 });
            Body.Controls.Remove(_params);
            _params.Dock = DockStyle.Fill;
            _paramsOpen = false;
            _params.Hide();
            _referenceRight.Controls.Add(_params);
            _referenceRight.Controls.Add(_receipt);
            _referenceRight.Controls.Add(_toolsAndPermissions);
            _referenceRight.Controls.Add(_receiptTitle);
            _referenceRight.Controls.Add(_analyzeAttachments);
            _referenceRight.Controls.Add(_clearFiles);
            _referenceRight.Controls.Add(_referenceFiles);
            _referenceRight.Controls.Add(_referenceContext);
            _referenceRight.Controls.Add(_referenceContextTitle);
            Body.Controls.Add(_referenceRight);
            Body.Controls.SetChildIndex(_referenceRight, Body.Controls.GetChildIndex(_sessionHost));
            _historyDivider = AddSideDivider(_sessionHost, DockStyle.Left, width => _historyWidth = width);
            _contextDivider = AddSideDivider(_referenceRight, DockStyle.Right, width => _contextWidth = width);
            Body.Resize += delegate { SizeReferencePanels(); };

            _referenceStatusBar = new Panel { Dock = DockStyle.Top, BackColor = Palette.HeaderBg };
            _referenceStatusBar.Paint += delegate(object sender, PaintEventArgs args)
            {
                using (var edge = new SolidBrush(Palette.IsLight ? Palette.GlassEdge : Palette.Accent))
                    args.Graphics.FillRectangle(edge, 0, 0, TiaWorkbenchStyle.Pixels(this, 3), _referenceStatusBar.Height);
            };
            _referenceStatus = Readout("ai-conversation-status", "当前任务状态", DockStyle.Fill, Palette.HeaderBg);
            _referenceStatus.AccessibleRole = AccessibleRole.StatusBar;
            _referenceStatus.ForeColor = Palette.Text;
            _referenceStatus.Font = UiKit.CachedFont("Microsoft YaHei UI", DesignTokens.Caption, FontStyle.Bold);
            _modelStatus = Readout("ai-current-model", "模型与可用性", DockStyle.Bottom, Palette.HeaderBg);
            _coreStop = new DarkButton("停止回复") { Name = "ai-reply-stop", Dock = DockStyle.Right, Palette = Palette };
            _coreStop.Click += delegate
            {
                if (_chat == null || _chat.Current == null || _chat.Current.Id != _chat.ActiveSessionId) return;
                if (_displayedTask != null) _chat.TryCancelAgentTask(_displayedTask);
                else if (_chat.ActiveTask == null) _chat.Cancel();
            };
            _referenceStatusBar.Controls.Add(_referenceStatus);
            _referenceStatusBar.Controls.Add(_modelStatus);
            _referenceStatusBar.Controls.Add(_coreStop);
            _referenceStatusBar.Resize += delegate { SizeReadouts(); };
            _input.Inner.TextChanged += delegate
            {
                bool command = AgentRuntime.IsExplicitLocalCommand(_input.Text.Trim());
                bool hasInput = !string.IsNullOrWhiteSpace(_input.Text);
                if (_commandDraft == command && _hasInput == hasInput) return;
                _commandDraft = command;
                _hasInput = hasInput;
                RefreshEngineeringContext();
            };
            _referenceRight.Resize += delegate { SizeReadouts(); };
            _chatCenter.Controls.Add(_referenceStatusBar);
            _chatCenter.Controls.SetChildIndex(_conversationCaption, _chatCenter.Controls.Count - 1);
            SizeReferencePanels();
            RefreshEmptyConversation();
            RefreshEngineeringContext();
        }

        private Splitter AddSideDivider(Control pane, DockStyle dock, Action<int> saveWidth)
        {
            var splitter = new Splitter { Dock = dock, MinExtra = 260, MinSize = 110, BackColor = Palette.Line, TabStop = false };
            Body.Controls.Add(splitter);
            Body.Controls.SetChildIndex(splitter, Body.Controls.GetChildIndex(pane));
            splitter.SplitterMoved += delegate { saveWidth(pane.Width); SizeReferencePanels(); };
            return splitter;
        }

        private TextBox Readout(string name, string caption, DockStyle dock, Color background)
        {
            return new TextBox { Name = name, AccessibleName = caption, Dock = dock, ReadOnly = true,
                Multiline = true, WordWrap = true, BorderStyle = BorderStyle.None, TabStop = false,
                BackColor = background, Font = _ctxInfo.Font, ForeColor = Palette.TextDim };
        }

        private static int ReadoutHeight(TextBox box, int minimumLines, int maximumLines)
        {
            int lines = 1;
            if (box.Width > 0 && box.TextLength > 0 && box.IsHandleCreated)
            {
                // Use the native edit control's actual wrapping, including unbroken identifiers.
                lines = box.GetLineFromCharIndex(box.TextLength - 1) - box.GetLineFromCharIndex(0) + 1;
            }
            bool overflow = lines > maximumLines;
            box.ScrollBars = overflow ? ScrollBars.Vertical : ScrollBars.None;
            box.TabStop = overflow || lines > 1;
            return Math.Max(minimumLines, Math.Min(maximumLines, lines)) * box.Font.Height + 2;
        }

        private bool _sizingReadouts;
        private void SizeReadouts()
        {
            if (_sizingReadouts || _modelStatus == null) return;
            _sizingReadouts = true;
            try
            {
                bool compact = Body.ClientSize.Height < TiaWorkbenchStyle.Pixels(this, 440);
                _referenceContext.Height = ReadoutHeight(_referenceContext, 3, compact ? 3 : 5) +
                    TiaWorkbenchStyle.Pixels(this, compact ? 2 : DesignTokens.Space12);
                if (_receipt.Visible && _receipt.Height > 0)
                    ReadoutHeight(_receipt, 1, Math.Max(1, (_receipt.Height - 2) / _receipt.Font.Height));
                _modelStatus.Height = ReadoutHeight(_modelStatus, 1, compact ? 1 : 2);
                int statusLines = Body.ClientSize.Height < TiaWorkbenchStyle.Pixels(this, 280) ? 1 : 2;
                _referenceStatusBar.Height = _referenceStatusBar.Padding.Vertical + _modelStatus.Height +
                    ReadoutHeight(_referenceStatus, 1, statusLines);
            }
            finally { _sizingReadouts = false; }
        }

        private void SizeReferencePanels()
        {
            int width = Body.ClientSize.Width;
            Func<int, int> px = value => TiaWorkbenchStyle.Pixels(this, value);
            bool compactHeight = Body.ClientSize.Height < px(440);
            bool showHistory = (_showHistory ?? width >= px(1040)) && !(_paramsOpen && width < px(760));
            bool showContext = _paramsOpen || (_showContext && width >= px(showHistory ? 760 : 610));
            bool compactWidth = width < px(530);
            int centerInset = px(compactWidth ? 3 : 8);
            int inputInset = px(compactWidth ? 4 : 10);
            _intentSelect.Width = Math.Max(px(compactWidth ? 92 : 108), _intentSelect.MeasureItemsWidth());
            int minHeader = _intentSelect.Width + TextRenderer.MeasureText(NewLineHint, _ctxInfo.Font).Width;
            int minEditor = Math.Max(minHeader, MinimumActionWidths().Sum()) + 2 * (centerInset + inputInset);
            int rightPadding = px(_paramsOpen ? (compactWidth ? 2 : 4) : 10);
            int minContext = _paramsOpen ? _modeSel.MeasureItemsWidth() + SystemInformation.VerticalScrollBarWidth +
                2 * (rightPadding + px(4)) : px(190);
            int maxHistoryWidth = Math.Max(px(110), Math.Min(width - (showContext ? px(535) : px(330)),
                width - minEditor - px(3) - (showContext ? minContext + px(3) : 0)));
            _sessionHost.Width = Math.Min(maxHistoryWidth, _historyWidth > 0 ? _historyWidth : Math.Max(px(132), Math.Min(px(235), width * 17 / 100)));
            int remaining = width - (showHistory ? _sessionHost.Width + px(3) : 0) - px(3);
            int maxContextWidth = Math.Min(Math.Max(minContext, remaining - px(340)), Math.Max(1, remaining - minEditor));
            int preferredContext = _contextWidth > 0 ? _contextWidth :
                Math.Max(px(_paramsOpen ? 234 : 220), Math.Min(px(288), width * (showHistory ? 21 : 28) / 100));
            _referenceRight.Width = Math.Min(maxContextWidth, Math.Max(minContext, preferredContext));
            _historyDivider.Width = _contextDivider.Width = px(3);
            _sessionHost.Visible = _historyDivider.Visible = showHistory;
            _referenceRight.Visible = _contextDivider.Visible = showContext;
            _sessionHost.Padding = new Padding(px(8));
            _sessionSearch.Placeholder = _sessionSearch.FitsPlaceholder("搜索历史会话", _sessionHost.DisplayRectangle.Width)
                ? "搜索历史会话" : "搜索会话";
            _referenceRight.Padding = new Padding(rightPadding);
            _chatCenter.Padding = new Padding(centerInset, 0, centerInset, 0);
            _sessionCaption.Height = _conversationCaption.Height = _referenceContextTitle.Height = px(32);
            _receiptTitle.Height = px(40);
            _receiptTitle.Visible = !_paramsOpen && !compactHeight;
            _conversationCaption.Visible = !compactHeight;
            _conversationCaption.Padding = new Padding(px(10), 0, 0, 0);
            _sessionSearch.Height = px(36);
            _sessions.RowHeight = px(44);
            _referenceFiles.RowHeight = px(40);
            _referenceFiles.Height = px(Body.ClientSize.Height < px(550) ? 38 : 64);
            _clearFiles.Height = _analyzeAttachments.Height = px(28);
            _toolsAndPermissions.Height = px(compactHeight ? 30 : 36);

            int inset = compactHeight ? 0 : px(DesignTokens.Space4);
            _referenceStatusBar.Padding = new Padding(px(10), inset, px(8), inset);
            SizeReadouts();
            _coreStop.Width = Math.Max(px(104), TextRenderer.MeasureText(_coreStop.Text, _coreStop.Font).Width + px(14));

            _composer.Padding = new Padding(inputInset, px(compactHeight ? 3 : 6), inputInset, px(compactHeight ? 4 : 8));
            _composerFooter.Padding = new Padding(0, px(compactHeight ? 4 : 8), 0, 0);
            _ctxInfo.Padding = new Padding(px(8), 0, px(4), 0);
            FitComposerHints();
        }

        private void RefreshCore()
        {
            if (_referenceStatus == null) return;
            var session = _chat == null ? null : _chat.Current;
            bool active = session != null && _chat.Busy && session.Id == _chat.ActiveSessionId;
            var latest = session == null ? null : session.Messages.LastOrDefault(m => m.Role == "assistant");
            var turn = session == null ? null : session.Messages.LastOrDefault(m => m.Role == "user");
            var task = active ? _chat.ActiveTask : CurrentTask(session, turn == null ? "" : turn.AgentTaskId);
            string status = active ? _chat.Status ?? "" : "";
            bool stopping = active && _chat.CancellationPending;
            if (stopping) status = "正在请求取消 · 保留已收到的内容";
            else if (task != null && task.State != "running")
            {
                status = task.State == "awaiting_approval" && status.StartsWith("等待人工确认", StringComparison.Ordinal)
                    ? status : AgentTaskText.Summary(task, false);
            }
            else if (active)
            {
                if (string.IsNullOrWhiteSpace(status)) status = "正在启动任务";
                else if (latest != null && latest.Streaming && !string.IsNullOrEmpty(latest.Content) &&
                    status.StartsWith("正在接收回复", StringComparison.Ordinal)) status += " · " + latest.Content.Length + " 字符";
            }
            else if (_receiptUnavailable) status = "无法读取这条任务的执行回执";
            else if (turn != null && !string.IsNullOrEmpty(turn.AgentTaskId)) status = "正在读取执行回执";
            else if (latest == null) status = "等待输入";
            else if (latest.ErrorKind == "cancelled") status = "回复已停止";
            else if (!string.IsNullOrEmpty(latest.Error)) status = "回复失败 · " + latest.Error;
            else status = string.IsNullOrEmpty(latest.Content) ? "就绪" : "历史回复";
            if (!active)
            {
                if (_chat != null && _chat.Busy) status = "其他会话正在运行 · 结束后可发送";
                else if (!string.IsNullOrEmpty(_attachmentNotice)) status = _attachmentNotice;
                else if (_commandDraft) status = "本机命令草稿 · 请检查参数后按 Enter 发送";
            }
            _referenceStatus.Text = status;
            _referenceStatus.AccessibleDescription = status;
            _coreStop.Visible = active && (task == null || AgentRunStatus.IsActive(task.State));
            _displayedTask = task;
            _coreStop.Enabled = active && !stopping;
            if (_conversationCaption != null)
                _conversationCaption.Text = session == null ? "新对话" : session.Title;
            ShowReceipt(task, stopping, active, turn != null && !string.IsNullOrEmpty(turn.AgentTaskId));
            RefreshModelStatus();
        }

        private AgentTask CurrentTask(ChatSession session, string id)
        {
            if (session == null || string.IsNullOrEmpty(id))
            {
                _receiptKey = null;
                _archivedTask = null;
                _receiptUnavailable = false;
                return null;
            }
            var active = _chat.ActiveTask;
            if (active != null && active.Id == id) return active;
            string key = AiEnvironment.Mode + ":" + session.ProjectId + ":" + session.Id + ":" + id;
            if (_receiptKey != key)
            {
                _receiptKey = key;
                _archivedTask = null;
                _receiptUnavailable = false;
                ReadReceipt(key, id, session.Id, session.ProjectId, AiEnvironment.Mode);
            }
            return _archivedTask;
        }

        private async void ReadReceipt(string key, string id, string sessionId, string projectId, string environment)
        {
            var chat = _chat;
            AgentTask item = null;
            try { item = await Task.Run(() => chat.ReadAgentTask(id, sessionId, projectId, environment)); }
            catch (Exception error) { AppLog.Write("warn", "ai", "读取会话任务回执失败：" + error.GetType().Name); }
            if (IsDisposed || _receiptKey != key) return;
            _archivedTask = item;
            _receiptUnavailable = item == null;
            RefreshCore();
        }

        private void ShowReceipt(AgentTask task, bool stopping, bool active, bool hasTaskId)
        {
            string title = active ? "当前执行" : hasTaskId ? "历史回执" : "执行回执";
            _receiptTitle.Text = task == null ? title : title + " · " + task.Steps.Count + " 步";
            string empty = active ? "等待任务回执" : hasTaskId
                ? (_receiptUnavailable ? "无法读取这条任务的执行回执" : "正在读取执行回执")
                : "发送后可查看任务 ID 和执行步骤。";
            string text = empty;
            if (task != null)
            {
                var lines = new List<string> { AgentTaskText.Summary(task, stopping) };
                if (task.Mode == "model") lines.Add("模型 · " + task.Model);
                else if (!string.IsNullOrWhiteSpace(task.RoutingReason)) lines.Add(task.RoutingReason);
                if (task.StartedAt > 0 && task.EndedAt >= task.StartedAt && !AgentRunStatus.IsActive(task.State))
                    lines.Add("总耗时 " + (task.EndedAt - task.StartedAt) + " ms");
                if (task.Steps.Count > 0) lines.Add("");
                lines.AddRange(task.Steps.Select((step, index) => (index + 1) + ". " + AgentTaskText.Step(step, false)));
                lines.Add("\r\n任务 ID");
                lines.Add(task.Id);
                text = string.Join("\r\n", lines);
            }
            _receipt.ForeColor = task == null ? Palette.TextDim : Palette.Text;
            _receipt.AccessibleDescription = _receiptTitle.Text + "，" + (task == null ? empty : AgentTaskText.Summary(task, stopping));
            if (_receipt.Text != text) _receipt.Text = text;
        }

        private int[] MinimumActionWidths()
        {
            return new[] { _referenceAttach, _referenceModel, _btnSend }.Select(button => TextRenderer.MeasureText(
                button == _btnSend ? "发送中…" : button.Text, button.Font).Width + TiaWorkbenchStyle.Pixels(this, 4)).ToArray();
        }

        private const string NewLineHint = "Shift+Enter 换行";
        private bool _fittingComposer;
        private void FitComposerHints()
        {
            if (_fittingComposer || _composerTitle == null || _referenceAttach == null || _referenceStatusBar == null) return;
            int width = _chatCenter.DisplayRectangle.Width - _composer.Padding.Horizontal;
            if (width <= 0) return;
            _fittingComposer = true;
            try
            {
                Func<int, int> px = value => TiaWorkbenchStyle.Pixels(this, value);
                bool compact = Body.ClientSize.Height < px(440);
                var actions = new[] { _referenceAttach, _referenceModel, _btnSend };
                int[] minimum = MinimumActionWidths();
                bool tight = minimum.Sum(value => Math.Max(px(88), value)) > width;
                for (int i = 0; i < actions.Length; i++)
                    actions[i].Width = tight ? minimum[i] : Math.Max(px(88), minimum[i]);

                const string send = "Enter 发送", both = send + " · " + NewLineHint;
                bool empty = _chat == null || _chat.Current == null || _chat.Current.Messages.Count == 0;
                string title = empty ? "输入工程问题" : "工程问题";
                int left = _referenceAttach.Width + _referenceModel.Width;
                _actionGap.Width = Math.Min(px(DesignTokens.Space8), Math.Max(0, width - left - _btnSend.Width));
                left += _actionGap.Width;
                int gap = Math.Max(0, width - left - _btnSend.Width);
                int space = gap - _ctxInfo.Padding.Horizontal;
                int titleWidth = Math.Max(1, width - _intentSelect.Width);
                string footer = both;
                if (TextRenderer.MeasureText(both, _ctxInfo.Font).Width > space)
                {
                    bool showSend = TextRenderer.MeasureText(send, _ctxInfo.Font).Width <= space;
                    footer = showSend ? send : "";
                    string combined = title + " · " + NewLineHint;
                    title = !showSend ? send + "\r\n" + NewLineHint :
                        TextRenderer.MeasureText(combined, _sessionCaption.Font).Width <= titleWidth ? combined : NewLineHint;
                }
                _composerTitle.Font = TextRenderer.MeasureText(title, _sessionCaption.Font).Width <= titleWidth
                    ? _sessionCaption.Font : _ctxInfo.Font;
                _composeHeader.Height = Math.Max(px(compact ? 25 : 32),
                    TextRenderer.MeasureText(title, _composerTitle.Font).Height + px(3));
                _composerFooter.Height = px(compact ? 32 : 48);
                int chrome = _composer.Padding.Vertical + _composeHeader.Height + _composerFooter.Height;
                // DarkInput leaves six pixels on each side of its native multiline editor.
                // Allocate complete text rows and keep the author and final reply line readable.
                int line = _input.Inner.Font.Height;
                int room = _chatCenter.DisplayRectangle.Height - _referenceStatusBar.Height -
                    _conversationCaption.Height - chrome - 12;
                int rows = empty ? Math.Max(3, Math.Min(6, room / line)) : 3;
                if (!empty && compact && room - rows * line < _board.SingleLineReplyHeight) rows = 2;
                _composer.Height = chrome + 12 + rows * line;
                _composerTitle.Text = title;
                _ctxInfo.Text = footer;
                _composerTitle.SetBounds(0, 0, titleWidth, _composeHeader.Height);
                _ctxInfo.SetBounds(left, _composerFooter.Padding.Top, gap, _composerFooter.Height - _composerFooter.Padding.Top);
            }
            finally { _fittingComposer = false; }
        }

        private void RefreshEmptyConversation()
        {
            if (_composerTitle == null) return;
            var session = _chat == null ? null : _chat.Current;
            bool empty = session == null || session.Messages.Count == 0;
            FitComposerHints();
            _composer.Dock = empty ? DockStyle.Top : DockStyle.Bottom;
            _board.Visible = !empty;
        }

        private void RefreshEngineeringContext()
        {
            if (_referenceContext == null) return;
            var project = _chat == null ? null : _chat.Project;
            var files = _chat == null ? new string[0] : _chat.PendingFiles;
            if (!Store.Settings.AiFileAccess && files.Length == 0) _attachmentNotice = "";
            bool includeFiles = files.Length > 0 && Intent == AgentIntent.Analysis && !_commandDraft;
            string fileStatus = project == null ? "使用附件前请先绑定项目" : !Store.Settings.AiFileAccess ? "AI 文件访问已关闭" : "待发附件 " + files.Length + " 个" +
                (files.Length > 0 && !includeFiles ? " · 本次不发送" : "");
            _referenceContext.Text = (project == null ? "未选择工程项目" : project.Name) + "\r\n" +
                (project == null ? "全局工作区" : project.AllowExternalAi ? "项目允许外部模型" : "项目限用本机模型") + "\r\n" +
                fileStatus;
            _referenceContext.AccessibleDescription = _referenceContext.Text;
            _referenceFiles.SetRows(files.Select(path => new ListRow { Cells = new[] { System.IO.Path.GetFileName(path) }, Tag = path }).ToList());
            _referenceFiles.Visible = _clearFiles.Visible = files.Length != 0;
            _clearFiles.Enabled = _chat != null && !_chat.Busy;
            _analyzeAttachments.Visible = includeFiles && !_paramsOpen;
            var provider = _chat == null ? null : _chat.ResolveProvider(_chat.Current);
            _analyzeAttachments.Enabled = includeFiles && _chat != null && !_chat.Busy && Store.Settings.AiFileAccess &&
                AgentEngineeringTools.PermitsValidation(provider) && ModelRestriction(provider, ChatService.EffectiveModel(_chat.Current, provider)).Length == 0;
            if (!_analyzeAttachments.Enabled && _analyzeAttachments.Checked) _analyzeAttachments.Checked = false;
            RefreshCore();
        }

        private AgentIntent Intent
        {
            get
            {
                if (_intentSelect == null) return AgentIntent.Automatic;
                return _intentSelect.SelectedIndex == 1 ? AgentIntent.Analysis :
                    _intentSelect.SelectedIndex == 2 ? AgentIntent.Task : AgentIntent.Chat;
            }
        }

        private string ModelRestriction(AiProvider provider, string model)
        {
            return AgentRuntime.ModelRestriction(provider, model, _chat == null ? null : _chat.Project,
                _chat != null && _chat.Current != null && _chat.Current.ContainsValidationData, AiEnvironment.Mode);
        }

        private bool _commandDraft, _hasInput;

        private void RefreshModelStatus()
        {
            if (_modelStatus == null || _chat == null) return;
            var task = _displayedTask;
            var last = _chat.Current == null ? null : _chat.Current.Messages.LastOrDefault();
            string text;
            if (_chat.Busy && task != null && task.Id == _chat.ActiveTaskId)
                text = task.Mode == "model" ? "运行模型 · " + task.Model : "本地执行 · " + task.RoutingReason;
            else if (_commandDraft) text = "显式本机命令 · 不调用模型";
            else if (!_hasInput && _chat.PendingFiles.Length == 0 && last != null && last.Role == "assistant" &&
                last.ToolName == AgentEngineeringTools.CompareTagsTool)
                text = "本次核对在本机执行 · 未调用模型";
            else if (_chat.PendingFiles.Length != 0 && Intent == AgentIntent.Analysis && !_analyzeAttachments.Checked)
                text = "本机读取附件 · 带出处和 SHA-256";
            else
            {
                var provider = _chat.ResolveProvider(_chat.Current);
                var model = ChatService.EffectiveModel(_chat.Current, provider);
                var restriction = ModelRestriction(provider, model);
                if (restriction.Length == 0) text = "会话模型 · " + provider.Name + " / " + model;
                else if (provider != null) text = "模型不可用 · " + restriction;
                else if (!_hasInput && task != null && task.Mode == "local" && task.State == "succeeded")
                    text = "本次在本机执行 · 未调用模型";
                else text = "尚未配置模型 · 在「选择模型」中添加服务商";
            }
            _modelStatus.Text = text;
            _modelStatus.AccessibleDescription = text;
            SizeReadouts();
        }

        private void ShowToolPermissions()
        {
            if (_chat == null) return;
            var provider = _chat.ResolveProvider(_chat.Current);
            var restriction = ModelRestriction(provider, ChatService.EffectiveModel(_chat.Current, provider));
            var lines = new List<string> { _modelStatus.Text,
                Store.Settings.AiFileAccess ? "文件工具仍须检查所选文件、授权目录和项目边界。" : "AI 文件访问当前关闭。",
                "" };
            if (Intent == AgentIntent.Chat) lines.Add("日常聊天使用文字回复。仍可手动输入显式本地命令。");
            else if (restriction.Length > 0 || (Intent == AgentIntent.Analysis && _chat.PendingFiles.Length != 0 && !_analyzeAttachments.Checked))
                lines.Add("本地工具\r\n文件名检索、选定附件正文读取、工程换算；项目资料查询依赖当前权限。");
            else
            {
                lines.AddRange(ToolRegistry.Instance.ToolsForProject(_chat.Project)
                    .Where(tool => Intent != AgentIntent.Analysis || !AgentEngineeringTools.NeedsConfirmation(tool))
                    .Select(tool => tool.Name + (AgentEngineeringTools.NeedsConfirmation(tool) ? " · 每次须确认" : " · 只读")));
                if (_chat.Project != null)
                {
                    lines.Add("工程资料比较、Tag 查询 · 项目范围内");
                    if (AgentEngineeringTools.PermitsValidation(provider)) lines.Add("项目验证、故障案例和已授权 MCP · 本机模型，MCP 调用须确认");
                }
            }
            if (_chat.Project != null)
                lines.Add("跨系统 Tag 核对 · 本机只读。可在统一工程 Tag 中选择两个系统，或输入本地命令。\r\n" +
                    "工具 {\"name\":\"engineering.compare_tags\",\"args\":{\"left\":\"系统 A 的 ID\",\"right\":\"系统 B 的 ID\"}}");
            using (var dialog = new Form { Text = "当前模式的工具与授权", ClientSize = new Size(560, 360),
                StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Dpi })
            {
                dialog.Controls.Add(new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
                    Text = string.Join("\r\n", lines), ForeColor = Palette.Text, BackColor = Palette.CardBg, Font = _referenceContext.Font });
                dialog.ShowDialog(this);
            }
        }

        internal void ShowReferenceLayoutMenu(Control anchor)
        {
            if (_referenceContext == null) return;
            var menu = MenuBuilder.Create(Palette);
            var history = MenuBuilder.Item(_sessionHost.Visible ? "折叠会话侧栏" : "展开会话侧栏", ToggleReferenceHistory);
            var context = MenuBuilder.Item(_showContext ? "折叠工程上下文" : "展开工程上下文", delegate
            { _showContext = !_showContext; SetReferenceOptions(false); FocusInput(); });
            menu.Items.AddRange(new ToolStripItem[] { history, context });
            menu.Closed += delegate { BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        internal void ToggleReferenceHistory()
        {
            _showHistory = !_sessionHost.Visible;
            if (_showHistory == true && Body.ClientSize.Width < TiaWorkbenchStyle.Pixels(this, 760))
                SetReferenceOptions(false);
            else SizeReferencePanels();
            if (_sessionHost.Visible) _sessionSearch.Inner.Focus();
            else FocusInput();
        }

        internal event Action<bool> ReferenceOptionsChanged;

        public void ToggleReferenceOptions() { SetReferenceOptions(!_paramsOpen); }

        private void SetReferenceOptions(bool open)
        {
            _paramsOpen = open;
            _params.Visible = open;
            _receipt.Visible = !open;
            SizeReferencePanels();
            RefreshEngineeringContext();
            var changed = ReferenceOptionsChanged;
            if (changed != null) changed(open);
        }

        private void AddPromptButton(Panel host, string title, string prompt)
        {
            var b = new DarkButton(title) { Palette = Palette };
            b.Click += delegate { _input.Inner.SelectedText = prompt + "\r\n\r\n"; FocusInput(); };
            host.Controls.Add(b);
        }

        private void AttachDocument()
        {
            if (_chat == null || _chat.Busy) return;
            if (_chat.Project == null) { ShowAttachmentStatus(ChatService.AttachmentProjectRequired); return; }
            if (!Store.Settings.AiFileAccess) { ShowAttachmentStatus("请先在设置 → 文件与隐私启用 AI 文件访问。"); return; }
            using (var dialog = new OpenFileDialog { Title = "选择提供给 AI&SI 的文档（仅授权所选文件）", Multiselect = true, Filter = "支持文档|*.pdf;*.docx;*.xlsx;*.xlsm;*.vsdx;*.txt;*.md;*.markdown;*.csv;*.tsv|所有文件|*.*" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (_chat.Project == null) { ShowAttachmentStatus(ChatService.AttachmentProjectRequired); return; }
                if (dialog.FileNames.Any(path => !_chat.Project.CanAccessPath(path)))
                { ShowAttachmentStatus("请选择当前项目目录内的文件。"); return; }
                if (_chat.PendingFiles.Concat(dialog.FileNames).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 8)
                { ShowAttachmentStatus("每次最多选择 8 个附件。"); return; }
                int added = dialog.FileNames.Count(path => _chat.AttachPath(path));
                if (added > 0 && _intentSelect != null) _intentSelect.SelectedIndex = 1;
                if (added > 0 && _intentSelect == null && string.IsNullOrWhiteSpace(_input.Text)) _input.Text = "读取所选附件";
                if (_analyzeAttachments != null) _analyzeAttachments.Checked = false;
                RefreshEngineeringContext();
                ShowAttachmentStatus(added == 0 ? "所选文件不存在或无法访问。" :
                    "已选择 " + added + " 个文件，发送后在本机读取正文。" + (added == dialog.FileNames.Length ? "" : "部分文件未加入。"));
                FocusInput();
            }
        }

        private void ShowAttachmentStatus(string message)
        {
            _attachmentNotice = message;
            _execution.Text = message;
            if (_referenceStatus != null) RefreshCore();
        }

        private void ToggleParams()
        {
            _paramsOpen = !_paramsOpen;
            _params.Visible = _paramsOpen;
        }

        // ---------------- 数据绑定 ----------------

        public void Reload()
        {
            if (!IsHandleCreated) return;
            ReloadSessionList();
            // NOVA resolves its model from the session. The hidden classic selector must not write it back.
            if (_referenceContext == null) ReloadProviders();
            ReloadGenerationOptions();
            ReloadMessages();
            UpdateButtons();
        }

        private void ReloadGenerationOptions()
        {
            if (_chat == null || _chat.Current == null || _modeSel == null) return;
            switch ((_chat.Current.DomainMode ?? "automation").ToLowerInvariant())
            {
                case "plc": _modeSel.SelectedIndex = 1; break;
                case "dcs": _modeSel.SelectedIndex = 2; break;
                case "validation": _modeSel.SelectedIndex = 3; break;
                case "troubleshoot": _modeSel.SelectedIndex = 4; break;
                case "general": _modeSel.SelectedIndex = 5; break;
                default: _modeSel.SelectedIndex = 0; break;
            }
            double t = _chat.Current.Temperature;
            _tempSel.SelectedIndex = t <= 0.05 ? 0 : t <= 0.35 ? 1 : t <= 0.8 ? 2 : t <= 1.2 ? 3 : 4;
            _maxTokens.Text = _chat.Current.MaxTokens.ToString();
        }

        private void ReloadProviders()
        {
            _loadingProviders = true;
            try
            {
                var list = _providers == null ? new List<AiProvider>() : _providers.Providers.Where(p => p.Enabled).ToList();
                var names = list.Select(p => p.Name + " · " + (string.IsNullOrEmpty(p.Model) ? "未设模型" : p.Model)).ToArray();
                _providerSel.Inner.Items.Clear();
                _providerSel.Inner.Items.AddRange(names);
                var cur = _chat == null ? null : _chat.Current;
                int idx = 0;
                if (cur != null && _providers != null)
                {
                    var p = _providers.Get(cur.ProviderId);
                    if (p != null) idx = Math.Max(0, list.FindIndex(x => x.Id == p.Id));
                }
                if (names.Length > 0) _providerSel.SelectedIndex = idx;
                if (cur != null && !string.IsNullOrEmpty(cur.Model)) _modelInput.Text = cur.Model;
                else if (list.Count > 0 && string.IsNullOrEmpty(_modelInput.Text)) _modelInput.Text = list[0].Model;
            }
            catch (Exception ex) { AppLog.Write("warn", "silent", "ChatView.cs " + ex.Message); }
            finally { _loadingProviders = false; }
        }

        private void ReloadSessionList()
        {
            var rows = new List<ListRow>();
            if (_chat != null)
            {
                foreach (var s in _chat.Sessions.Where(session=>_sessionSearch==null||_sessionSearch.Text.Length==0||session.Title.IndexOf(_sessionSearch.Text,StringComparison.OrdinalIgnoreCase)>=0))
                {
                    rows.Add(new ListRow
                    {
                        Icon = s.Channel=="hologram" ? "◉" : "💬",
                        Cells = new[] { s.Title, UiKit.HumanTime(s.UpdatedAt) },
                        Tag = s.Id,
                        Accent = _chat.Current != null && _chat.Current.Id == s.Id ? Palette.Accent : (Color?)null
                    });
                }
            }
            _sessions.SetRows(rows);
            if (_referenceContext != null && _chat != null && _chat.Current != null)
                _sessions.SelectIndex(rows.FindIndex(row => (string)row.Tag == _chat.Current.Id));
        }

        private void ReloadMessages()
        {
            RefreshEmptyConversation();
            if (_chat == null || _chat.Current == null) { _board.SetMessages(new List<ChatMessage>()); return; }
            bool switched = _displayedSessionId != _chat.Current.Id;
            if (switched)
            {
                _attachmentNotice = "";
                if (_analyzeAttachments != null) _analyzeAttachments.Checked = false;
            }
            if (_displayedProjectId != (_chat.Current.ProjectId ?? ""))
            {
                _displayedProjectId = _chat.Current.ProjectId ?? "";
                _sessionDrafts.Clear();
                _input.Text = "";
                if (_sessionSearch != null) _sessionSearch.Text = "";
            }
            else if (switched)
            {
                if (_displayedSessionId != null)
                {
                    if (_input.Inner.TextLength == 0) _sessionDrafts.Remove(_displayedSessionId);
                    else _sessionDrafts[_displayedSessionId] = _input.Text;
                }
                string draft;
                _input.Text = _sessionDrafts.TryGetValue(_chat.Current.Id, out draft) ? draft : "";
            }
            _displayedSessionId = _chat.Current.Id;
            _board.SetMessages(_chat.Current.Messages);
            if (switched) _board.ScrollToEnd();
            if (_referenceContext == null)
                _ctxInfo.Text = (_chat.Current.Messages.Count) + " 条消息 · 上下文 " + Math.Min(20, _chat.Current.Messages.Count) + " 条";
        }

        private void UpdateButtons()
        {
            bool busy = _chat != null && _chat.Busy;
            _btnStop.Enabled = busy;
            _btnSend.Enabled = !busy;
            _btnRegen.Enabled = !busy && _chat != null && _chat.Current != null && _chat.Current.Messages.Any(m => m.Role == "user");
            _btnSend.Text = busy ? "发送中…" : "发送";
            if (_chat != null && _chat.Current != null)
            {
                var p = _providers == null ? null : _providers.Get(_chat.Current.ProviderId);
                _status.Text = (p != null ? p.Name : "未配置") + " · " + (_chat.Current.Model ?? "");
                if (!string.IsNullOrEmpty(_chat.Status)) _status.Text += " · " + _chat.Status;
            }
            _btnStop.Invalidate(); _btnSend.Invalidate();
            RefreshEngineeringContext();
        }

        // ---------------- 事件 ----------------

        private void OnChatChanged()
        {
            SafeUi(delegate
            {
                ReloadSessionList();
                ReloadMessages();
                UpdateButtons();
            });
        }

        private void OnDelta(ChatMessage m)
        {
            System.Threading.Interlocked.Exchange(ref _pendingDelta, m);
        }

        private void FlushStreaming()
        {
            if (IsDisposed || !Visible) return;
            var message = System.Threading.Interlocked.Exchange(ref _pendingDelta, null);
            if (message == null || _chat == null || _chat.Current == null || !_chat.Current.Messages.Any(x => x.Id == message.Id)) return;
            _board.UpdateStreaming(message);
            RefreshCore();
            _execution.Text = (_chat.Status ?? "接收回复") + " · 已收到 " + (message.Content ?? "").Length + " 字符";
        }

        private void OnStatus(string s)
        {
            SafeUi(delegate { if (_chat != null) { _status.Text = s; _execution.Text = "AI&SI · " + s; RefreshCore(); } });
        }

        private void SafeUi(Action a)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) BeginInvoke(a); else a();
            }
            catch (Exception ex) { AppLog.Write("warn", "silent", "ChatView.cs " + ex.Message); }
        }

        // ---------------- 操作 ----------------

        private void Send()
        {
            if (_chat == null) { _status.Text = "AI 服务未初始化"; return; }
            if (_chat.Busy || _chat.Current == null) return;
            var text = _input.Text;
            if (_chat.Project == null && _chat.PendingFiles.Length > 0)
            { ShowAttachmentStatus(ChatService.AttachmentProjectRequired); return; }
            if (string.IsNullOrWhiteSpace(text) && _chat.PendingFiles.Length == 0) return;
            if (_referenceContext == null) ApplyProviderSelection();
            ApplyGenerationOptions();
            bool modelAnalysis = _analyzeAttachments != null && _analyzeAttachments.Checked;
            _attachmentNotice = "";
            if (!_chat.Send(text, Intent, modelAnalysis)) return;
            _input.Text = "";
            if (_analyzeAttachments != null) _analyzeAttachments.Checked = false;
            _board.ScrollToEnd();
        }

        private void ApplyGenerationOptions()
        {
            if (_chat == null) return;
            string[] keys = { "automation", "plc", "dcs", "validation", "troubleshoot", "general" };
            double[] temps = { 0.0, 0.3, 0.7, 1.0, 1.5 };
            int mi = _modeSel == null ? 0 : Math.Max(0, Math.Min(keys.Length - 1, _modeSel.SelectedIndex));
            int ti = _tempSel == null ? 2 : Math.Max(0, Math.Min(temps.Length - 1, _tempSel.SelectedIndex));
            int max; if (!int.TryParse(_maxTokens == null ? "0" : _maxTokens.Text, out max)) max = 0;
            _chat.SetGenerationOptions(keys[mi], temps[ti], max);
        }

        private void ApplyProviderSelection()
        {
            if (_chat == null || _providers == null) return;
            var list = _providers.Providers.Where(p => p.Enabled).ToList();
            int i = _providerSel.SelectedIndex;
            if (i < 0 || i >= list.Count) return;
            var picked = list[i];
            var model = string.IsNullOrWhiteSpace(_modelInput.Text) ? picked.Model : _modelInput.Text.Trim();
            _chat.SetProvider(picked.Id, model);
        }

        private void SwitchSession()
        {
            if (_chat == null) return;
            var row = _sessions.SelectedRow;
            if (row == null) return;
            _chat.SwitchSession((string)row.Tag);
            ReloadMessages();
            UpdateButtons();
        }

        private void ShowSessionMenu(Point p)
        {
            if (_chat == null) return;
            var menu = MenuBuilder.Create(Palette);
            menu.Items.Add(MenuBuilder.Item("重命名", delegate
            {
                var row = _sessions.SelectedRow;
                if (row == null) return;
                var name = Prompt.Input(this, "重命名会话", "标题", row.Cells[0], Palette);
                if (name != null) { _chat.RenameSession((string)row.Tag, name); ReloadSessionList(); }
            }));
            menu.Items.Add(MenuBuilder.Item("删除", delegate
            {
                var row = _sessions.SelectedRow;
                if (row == null) return;
                if (!Prompt.Confirm(this, "删除会话", "删除「" + row.Cells[0] + "」？", Palette)) return;
                _chat.DeleteSession((string)row.Tag);
                ReloadSessionList();
                ReloadMessages();
            }));
            menu.Show(_sessions, p);
        }

        private void ClearSession()
        {
            if (_chat == null) return;
            if (!Prompt.Confirm(this, "清空会话", "清空当前会话的所有消息？（会话本身保留）", Palette)) return;
            _chat.ClearCurrent();
            ReloadMessages();
        }

        private void CopyLast()
        {
            if (_chat == null || _chat.Current == null) return;
            var msg = _chat.Current.Messages.LastOrDefault(m => m.Role == "assistant" && !string.IsNullOrEmpty(m.Content));
            if (msg == null) { _status.Text = "没有可复制的回复"; return; }
            CopyText(msg.Content);
        }

        private void CopyText(string text)
        {
            try
            {
                Clipboard.SetText(text ?? "");
                _status.Text = "已复制到剪贴板";
            }
            catch (Exception ex) { _status.Text = "复制失败：" + ex.Message; }
        }

        public void FocusInput() { try { _input.Inner.Focus(); } catch (Exception ex) { AppLog.Write("warn", "silent", "ChatView.cs " + ex.Message); } }

        public void SetPrompt(string text)
        {
            _input.Text = text ?? "";
            if (_intentSelect != null && _chat != null && _chat.PendingFiles.Length != 0) _intentSelect.SelectedIndex = 1;
            RefreshEngineeringContext();
            FocusInput();
        }

        internal void SetTagDraft(string command)
        {
            SetPrompt(command);
            if (_intentSelect != null) _intentSelect.SelectedIndex = 1;
            _input.Inner.Select(0, 0);
        }

        public override void ApplyPalette(Palette palette)
        {
            base.ApplyPalette(palette);
            _board.ApplyPalette(palette);
            if (_composerTitle == null) return;
            _composer.BackColor = _composerFooter.BackColor = _sessionHost.BackColor = palette.CardBg;
            _referenceStatusBar.BackColor = _modelStatus.BackColor = _referenceStatus.BackColor = palette.HeaderBg;
            _referenceContext.BackColor = palette.CardBg;
            _modelStatus.ForeColor = _referenceContext.ForeColor = palette.TextDim;
            _referenceStatus.ForeColor = _receiptTitle.ForeColor = palette.Text;
            _sessionCaption.BackColor = palette.CardBg;
            _receipt.BackColor = palette.CardBg;
            _receipt.ForeColor = _displayedTask == null ? palette.TextDim : palette.Text;
            _analyzeAttachments.ForeColor = palette.Text;
            _historyDivider.BackColor = _contextDivider.BackColor = palette.Line;
            _composerTitle.ForeColor = _conversationCaption.ForeColor = _sessionCaption.ForeColor = _referenceContextTitle.ForeColor = palette.Text;
        }

        protected override void OnActivated()
        {
            if (_chat != null) _chat.RefreshPermissions();
            Reload();
            FocusInput();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_streamUi != null) { _streamUi.Stop(); _streamUi.Dispose(); }
                if (_chat != null) { _chat.Changed -= OnChatChanged; _chat.MessageDelta -= OnDelta; _chat.StatusChanged -= OnStatus; }
            }
            base.Dispose(disposing);
        }

        // =====================================================================
        // 消息绘制区
        // =====================================================================

        internal class MessageBoard : Control
        {
            private readonly List<ChatMessage> _messages = new List<ChatMessage>();
            private readonly List<Bubble> _bubbles = new List<Bubble>();
            private readonly HashSet<string> _expandedTools = new HashSet<string>();
            private readonly Dictionary<string, Measurement> _measurements = new Dictionary<string, Measurement>();
            private class Measurement
            {
                public string Content, Error, ToolName, ToolResult;
                public int Height, HeaderLines;
                public List<string> ToolLines;
            }
            private int _scroll;
            private int _lastMessageTop;
            private string _shownLocalReply;
            private int _contentH;
            private int _lastHeight;
            private Palette _p;
            public bool UseCardSurface;
            private System.Windows.Forms.Timer _cursorTimer;
            private bool _cursorOn = true;
            private string _hoverCopyId;

            public event Action<string> CopyRequested;

            public MessageBoard(Palette p)
            {
                _p = p;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = p.Bg;
                _cursorTimer = new System.Windows.Forms.Timer { Interval = 400 };
                _cursorTimer.Tick += delegate { if (Visible && _messages.Any(x => x.Streaming)) { _cursorOn = !_cursorOn; Invalidate(); } };
                _cursorTimer.Start();
                SetStyle(ControlStyles.Selectable, true);
                AccessibleName = "对话消息";
                TabStop = true;
            }

            public void ApplyPalette(Palette p) { _p = p; BackColor = p.Bg; Invalidate(); }

            public void SetMessages(List<ChatMessage> list)
            {
                bool follow = _scroll >= MaxScroll - 3;
                var ids = new HashSet<string>((list ?? new List<ChatMessage>()).Select(x => x.Id));
                foreach (var id in _measurements.Keys.Where(x => !ids.Contains(x)).ToArray()) _measurements.Remove(id);
                _expandedTools.IntersectWith(ids);
                _messages.Clear();
                if (list != null) _messages.AddRange(list);
                Rebuild();
                _scroll = UseCardSurface && follow ? MaxScroll : Math.Min(_scroll, MaxScroll);
                // A local report arrives as one block. Start on its findings, not the trailing hashes.
                var last = _messages.LastOrDefault();
                if (last != null && last.Role == "assistant" && !string.IsNullOrEmpty(last.ToolName) &&
                    !last.Streaming && _shownLocalReply != last.Id)
                {
                    if (follow) _scroll = Math.Min(_lastMessageTop, MaxScroll);
                    _shownLocalReply = last.Id;
                }
                Invalidate();
            }

            public void UpdateStreaming(ChatMessage m)
            {
                if (m == null) return;
                bool follow = !UseCardSurface || _scroll >= MaxScroll - 3;
                bool found = false;
                for (int i = 0; i < _messages.Count; i++)
                {
                    if (_messages[i].Id == m.Id) { _messages[i] = m; found = true; break; }
                }
                if (!found) _messages.Add(m);
                Rebuild();
                _scroll = follow ? MaxScroll : Math.Min(_scroll, MaxScroll);
                Invalidate();
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                _measurements.Clear();
                Rebuild();
                _scroll = MaxScroll;
            }

            private void Rebuild()
            {
                _bubbles.Clear();
                // Measuring before the board is hosted creates a detached native window.
                if (!IsHandleCreated || _messages.Count == 0) { _contentH = 0; return; }
                _contentH = Pixels(12);
                int gap = Pixels(10), lastHeight = 0;
                using (var g = CreateGraphics())
                {
                    foreach (var m in _messages)
                    {
                        _lastMessageTop = _contentH;
                        lastHeight = Measure(g, m);
                        _contentH += lastHeight + gap;
                    }
                }
                if (UseCardSurface && _messages.Count != 0)
                {
                    // Keep the last bubble readable when the composer and status use most of a short window.
                    _contentH += Math.Min(Pixels(20), Math.Max(0, Height - lastHeight) / 2) - gap;
                }
                else _contentH += Pixels(20);
            }

            private int MaxScroll { get { return Math.Max(0, _contentH - Height); } }

            internal int SingleLineReplyHeight
            {
                get { return ReadingFont.Height + DetailFont.Height + Pixels(24) + 10; }
            }

            // Leave a line in common so even a line straddling a page edge can be read in full.
            private int PageDistance { get { return Math.Max(1, Height - ReadingFont.Height - Pixels(8)); } }

            public void ScrollToEnd()
            {
                _scroll = MaxScroll;
                Invalidate();
            }

            protected override void OnResize(EventArgs e)
            {
                bool followLatest = _scroll >= Math.Max(0, _contentH - _lastHeight) - 3;
                _lastHeight = Height;
                base.OnResize(e);
                _measurements.Clear();
                Rebuild();
                _scroll = followLatest ? MaxScroll : Math.Min(_scroll, MaxScroll);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                int movement = Math.Max(-PageDistance, Math.Min(PageDistance, e.Delta));
                _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll - movement));
                Invalidate();
            }

            protected override bool IsInputKey(Keys keyData)
            {
                var key = keyData & Keys.KeyCode;
                return key == Keys.PageUp || key == Keys.PageDown || key == Keys.Home || key == Keys.End ||
                    key == Keys.Enter || base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                switch (e.KeyCode)
                {
                    case Keys.Enter:
                        var tool = _bubbles.LastOrDefault(item => item.Message.Role == "tool");
                        if (tool != null) ToggleTool(tool);
                        break;
                    case Keys.Home: _scroll = 0; break;
                    case Keys.End: _scroll = MaxScroll; break;
                    case Keys.PageUp: _scroll = Math.Max(0, _scroll - PageDistance); break;
                    case Keys.PageDown: _scroll = Math.Min(MaxScroll, _scroll + PageDistance); break;
                    default: base.OnKeyDown(e); return;
                }
                e.Handled = e.SuppressKeyPress = true;
                Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                string id = null;
                foreach (var b in _bubbles) if (b.CopyRect.Contains(e.Location) || (b.Message.Role=="tool" && b.Rect.Contains(e.Location))) { id = b.Message.Id; break; }
                if (id != _hoverCopyId) { _hoverCopyId = id; Cursor = id != null ? Cursors.Hand : Cursors.Default; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hoverCopyId = null;
                Invalidate();
            }

            private void ToggleTool(Bubble bubble)
            {
                string id = bubble.Message.Id;
                if (!_expandedTools.Add(id)) _expandedTools.Remove(id);
                _measurements.Remove(id);
                int top = bubble.Rect.Top + _scroll;
                Rebuild();
                _scroll = Math.Min(MaxScroll, Math.Min(_scroll, top));
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                foreach (var b in _bubbles)
                {
                    if (b.Message.Role == "tool" && b.Rect.Contains(e.Location))
                    {
                        ToggleTool(b);
                        return;
                    }
                    if (b.CopyRect.Contains(e.Location) && !string.IsNullOrEmpty(b.Message.Content))
                    {
                        var h = CopyRequested;
                        if (h != null) h(b.Message.Content);
                        return;
                    }
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(UseCardSurface ? _p.CardBg : _p.Bg);

                if (_messages.Count == 0)
                {
                    if (!UseCardSurface) DrawEmpty(g);
                    return;
                }

                _bubbles.Clear();
                int y = Pixels(12) - _scroll;
                foreach (var m in _messages)
                {
                    int h = Measure(g, m);
                    if (y + h >= 0 && y < Height) DrawMessage(g, m, y);
                    y += h + Pixels(10);
                }

                if (MaxScroll > 0)
                {
                    int trackH = Height - 8;
                    int barH = Math.Max(30, (int)(trackH * (double)Height / _contentH));
                    int barY = 4 + (int)((trackH - barH) * (double)_scroll / Math.Max(1, MaxScroll));
                    Palette.FillRounded(g, Color.FromArgb(80, _p.TextFaint), new Rectangle(Width - 7, barY, 4, barH), 2);
                }
            }

            private void DrawEmpty(Graphics g)
            {
                int cx = Width / 2, cy = Height / 2 - 60;
                using (var f = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold))
                using (var fs = new Font("Microsoft YaHei UI", 9F))
                {
                    var t1 = "AI&SI";
                    var s1 = g.MeasureString(t1, f);
                    using (var brush = new SolidBrush(_p.Text)) g.DrawString(t1, f, brush, cx - s1.Width / 2, cy);
                    var tips = new[]
                    {
                        "总结一个文档的要点",
                        "帮我列出今天要做的三件事",
                        "对比两个文件的差异",
                        "把这个文件夹里的表格归类整理"
                    };
                    int y = cy + 40;
                    foreach (var tip in tips)
                    {
                        var s = g.MeasureString("· " + tip, fs);
                        using (var brush = new SolidBrush(_p.TextFaint)) g.DrawString("· " + tip, fs, brush, cx - s.Width / 2, y);
                        y += 22;
                    }
                }
            }

            private int Measure(Graphics g, ChatMessage m)
            {
                Measurement cached;
                if (_measurements.TryGetValue(m.Id, out cached) && ReferenceEquals(cached.Content, m.Content) &&
                    cached.Error == m.Error && cached.ToolName == m.ToolName && cached.ToolResult == m.ToolResult) return cached.Height;
                var measured = new Measurement { Content = m.Content, Error = m.Error, ToolName = m.ToolName, ToolResult = m.ToolResult };
                if (m.Role == "tool") MeasureTool(g, m, measured);
                else measured.Height = MeasureCore(g, m);
                _measurements[m.Id] = measured;
                return measured.Height;
            }

            private int BubbleWidth(ChatMessage message)
            {
                if (!UseCardSurface) return Math.Max(240, Width - 120);
                int preferred = Width * (message.Role == "user" ? 76 : 88) / 100;
                return Math.Max(Pixels(34), Math.Min(Width - Pixels(40), preferred));
            }

            private int Pixels(int size) { return TiaWorkbenchStyle.Pixels(this, size); }

            private Font ReadingFont { get { return UiKit.CachedFont("Microsoft YaHei UI", UseCardSurface ? DesignTokens.BodySm : 9.5F, FontStyle.Regular); } }
            private Font DetailFont { get { return UiKit.CachedFont("Microsoft YaHei UI", UseCardSurface ? DesignTokens.Caption : 8.5F, FontStyle.Regular); } }

            private int MeasureCore(Graphics g, ChatMessage m)
            {
                int contentWidth = BubbleWidth(m) - Pixels(28);
                int height = MessageBlocks(m).Sum(block => MarkdownLite.MeasureBlock(g, block, ReadingFont, contentWidth));
                if (string.IsNullOrEmpty(m.Content) && string.IsNullOrEmpty(m.Error)) height = MarkdownLite.LineHeight(g, ReadingFont);
                if (!string.IsNullOrEmpty(m.Error))
                    height += (height > 0 ? Pixels(4) : 0) + MarkdownLite.Wrap(g, m.Error, DetailFont, contentWidth).Count * MarkdownLite.LineHeight(g, DetailFont);
                return height + Pixels(24) + MarkdownLite.LineHeight(g, DetailFont);
            }

            private static List<MarkdownLite.Block> MessageBlocks(ChatMessage message)
            {
                string content = message.Content ?? "";
                if ((message.Role == "user" && content.StartsWith("工具 ", StringComparison.Ordinal)) ||
                    (message.Role == "assistant" && !string.IsNullOrEmpty(message.ToolName)))
                    return new List<MarkdownLite.Block> { new MarkdownLite.Block
                        { Kind = "plain", Text = content.Replace("\r\n", "\n") } };
                return MarkdownLite.Parse(message.Role == "assistant" ? Regex.Replace(content, @"```tool[\s\S]*?(?:```|$)",
                    "操作请求 · 结果见工具卡片", RegexOptions.IgnoreCase) : content);
            }

            private void MeasureTool(Graphics g, ChatMessage message, Measurement measured)
            {
                bool expanded = _expandedTools.Contains(message.Id);
                int width = Math.Max(1, BubbleWidth(message) - Pixels(28));
                string outcome;
                switch (message.ToolResult)
                {
                    case "succeeded": outcome = "已完成"; break;
                    case "failed": outcome = "未完成"; break;
                    case "cancelled": outcome = "已取消"; break;
                    case "mcp_unknown": outcome = "远端结果未知"; break;
                    default: outcome = "历史记录"; break;
                }
                string title = (expanded ? "▾ " : "▸ ") + (message.ToolName ?? "工具") + " · " + outcome;
                var lines = MarkdownLite.Wrap(g, title, DetailFont, width);
                measured.HeaderLines = lines.Count;
                lines.AddRange(MarkdownLite.Wrap(g, expanded ? "点击或按回车收起详情" : "点击或按回车查看详情", DetailFont, width));
                if (expanded)
                    lines.AddRange(MarkdownLite.Wrap(g, (message.Content ?? "").Replace("\r\n", "\n"), DetailFont, width));
                measured.ToolLines = lines;
                measured.Height = Pixels(14) + lines.Count * MarkdownLite.LineHeight(g, DetailFont);
            }

            private int DrawMessage(Graphics g, ChatMessage m, int y)
            {
                if (m.Role == "tool") return DrawToolCard(g, m, y);
                bool isUser = m.Role == "user";
                int w = BubbleWidth(m);
                int x = isUser ? Width - w - Pixels(20) : Pixels(20);
                int h = Measure(g, m);
                int bodyInset = Pixels(14), lineHeight = MarkdownLite.LineHeight(g, DetailFont);
                int bodyWidth = w - bodyInset * 2;
                var rect = new Rectangle(x, y, w, h);
                var bg = isUser ? UiKit.Mix(_p.PanelAlt, _p.Accent, 0.13) : _p.PanelAlt;
                Palette.FillRounded(g, bg, rect, DesignTokens.RadiusMedium);
                Palette.DrawRounded(g, _p.Line, rect, DesignTokens.RadiusMedium, 1f);
                if (!isUser)
                {
                    using (var bar = new SolidBrush(_p.Accent))
                        g.FillRectangle(bar, rect.X, y + Pixels(10), Pixels(3), h - Pixels(20));
                }

                int ty = y + Pixels(10);
                foreach (var block in MessageBlocks(m))
                    ty += MarkdownLite.DrawBlock(g, block, ReadingFont, rect.X + bodyInset, ty, bodyWidth, _p);
                if (!string.IsNullOrEmpty(m.Error))
                {
                    if (ty > y + Pixels(10)) ty += Pixels(4);
                    using (var brush = new SolidBrush(TiaWorkbenchStyle.Error(_p)))
                        foreach (var line in MarkdownLite.Wrap(g, m.Error, DetailFont, bodyWidth))
                        {
                            g.DrawString(line, DetailFont, brush, rect.X + bodyInset, ty);
                            ty += lineHeight;
                        }
                }
                int footerY = rect.Bottom - lineHeight - Pixels(5);
                var copyRect = new Rectangle(rect.Right - Pixels(52), footerY, Pixels(44), lineHeight);
                var speaker = (isUser ? "你" : string.IsNullOrEmpty(m.SpeakerName) ? (UseCardSurface ? "NOVA" : "AI&SI") : m.SpeakerName) +
                    (m.Interrupted ? " · 已打断" : "");
                int speakerX = x + bodyInset;
                if (m.Streaming)
                {
                    if (_cursorOn)
                        using (var cursor = new SolidBrush(_p.Accent))
                            g.FillRectangle(cursor, speakerX, footerY + Pixels(3), Pixels(3), lineHeight - Pixels(6));
                    speakerX += Pixels(8);
                }
                var speakerBounds = new Rectangle(speakerX, footerY, Math.Max(1, copyRect.Left - speakerX), lineHeight);
                TextRenderer.DrawText(g, speaker, DetailFont, speakerBounds, _p.TextDim,
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (_hoverCopyId == m.Id)
                    TextRenderer.DrawText(g, "复制", DetailFont, copyRect, _p.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                _bubbles.Add(new Bubble { Message = m, Rect = rect, CopyRect = copyRect });
                return h;
            }

            /// <summary>工具执行结果卡片（AI 真实执行的可视化证据）。</summary>
            private int DrawToolCard(Graphics g, ChatMessage m, int y)
            {
                int w = BubbleWidth(m);
                var accent = m.ToolResult == "succeeded" ? TiaWorkbenchStyle.Success(_p) :
                    m.ToolResult == "failed" || m.ToolResult == "mcp_unknown" ? TiaWorkbenchStyle.Error(_p) : _p.Text;
                int h = Measure(g, m);
                var measured = _measurements[m.Id];
                int lineHeight = MarkdownLite.LineHeight(g, DetailFont);
                var rect = new Rectangle(Pixels(20), y, w, h);
                // Long receipts can exceed a GDI path's usable extent. Only paint the visible rows.
                int margin = Pixels(24);
                var surface = Rectangle.FromLTRB(rect.Left, Math.Max(-margin, rect.Top), rect.Right, Math.Min(Height + margin, rect.Bottom));
                Palette.FillRounded(g, _p.HeaderBg, surface, DesignTokens.RadiusMedium);
                Palette.DrawRounded(g, accent, surface, DesignTokens.RadiusMedium, 1f);
                using (var bar = new SolidBrush(accent))
                    g.FillRectangle(bar, surface.X, surface.Y + Pixels(8), Pixels(3), surface.Height - Pixels(16));
                int firstY = y + Pixels(7);
                using (var heading = new SolidBrush(accent))
                using (var body = new SolidBrush(_p.TextDim))
                {
                    for (int i = Math.Max(0, -firstY / lineHeight); i < measured.ToolLines.Count; i++)
                    {
                        int top = firstY + i * lineHeight;
                        if (top >= Height) break;
                        g.DrawString(measured.ToolLines[i], DetailFont, i < measured.HeaderLines ? heading : body,
                            rect.X + Pixels(14), top);
                    }
                }
                _bubbles.Add(new Bubble { Message = m, Rect = rect });
                return h;
            }

            protected override void Dispose(bool disposing)
            {
                try { if (_cursorTimer != null) { _cursorTimer.Stop(); _cursorTimer.Dispose(); } } catch (Exception ex) { AppLog.Write("warn", "silent", "ChatView.cs " + ex.Message); }
                base.Dispose(disposing);
            }

            internal class Bubble
            {
                public ChatMessage Message;
                public Rectangle Rect;
                public Rectangle CopyRect;
            }
        }

        // =====================================================================
        // 轻量 Markdown 渲染（无第三方库）
        // =====================================================================

        internal static class MarkdownLite
        {
            public class Block
            {
                public string Kind = "p";    // p | h1 | h2 | code | bullet | ordered | quote
                public string Text = "";
                public int Level = 0;
            }

            private static readonly Regex InlineCode = new Regex("`([^`]+)`", RegexOptions.Compiled);
            private static readonly Regex Bold = new Regex(@"\*\*([^*]+)\*\*", RegexOptions.Compiled);
            private static readonly Regex Italic = new Regex(@"(?<!\*)\*([^*]+)\*(?!\*)", RegexOptions.Compiled);
            private static readonly Regex Link = new Regex(@"\[([^\]]+)\]\(([^)]+)\)", RegexOptions.Compiled);

            public static List<Block> Parse(string text)
            {
                var blocks = new List<Block>();
                if (string.IsNullOrEmpty(text)) return blocks;
                var lines = text.Replace("\r\n", "\n").Split('\n');
                bool inCode = false;
                var codeBuf = new StringBuilder();

                foreach (var raw in lines)
                {
                    var line = raw;
                    if (line.TrimStart().StartsWith("```"))
                    {
                        if (inCode)
                        {
                            blocks.Add(new Block { Kind = "code", Text = codeBuf.ToString() });
                            codeBuf.Length = 0;
                            inCode = false;
                        }
                        else inCode = true;
                        continue;
                    }
                    if (inCode) { codeBuf.AppendLine(line); continue; }

                    if (line.Trim().Length == 0)
                    {
                        if (blocks.Count > 0 && blocks[blocks.Count - 1].Kind != "gap") blocks.Add(new Block { Kind = "gap" });
                        continue;
                    }
                    var t = line.TrimStart();
                    if (t.StartsWith("### ")) blocks.Add(new Block { Kind = "h2", Text = t.Substring(4) });
                    else if (t.StartsWith("## ")) blocks.Add(new Block { Kind = "h2", Text = t.Substring(3) });
                    else if (t.StartsWith("# ")) blocks.Add(new Block { Kind = "h1", Text = t.Substring(2) });
                    else if (t.StartsWith("> ")) blocks.Add(new Block { Kind = "quote", Text = t.Substring(2) });
                    else if (t.StartsWith("- ") || t.StartsWith("* ")) blocks.Add(new Block { Kind = "bullet", Text = t.Substring(2) });
                    else if (Regex.IsMatch(t, @"^\d+\.\s")) blocks.Add(new Block { Kind = "ordered", Text = Regex.Replace(t, @"^\d+\.\s", "") });
                    else
                    {
                        if (blocks.Count > 0 && blocks[blocks.Count - 1].Kind == "p")
                            blocks[blocks.Count - 1].Text += " " + line.Trim();
                        else blocks.Add(new Block { Kind = "p", Text = line.Trim() });
                    }
                }
                if (inCode && codeBuf.Length > 0) blocks.Add(new Block { Kind = "code", Text = codeBuf.ToString() });
                return blocks;
            }

            public static int MeasureBlock(Graphics g, Block b, Font baseFont, int maxW)
            {
                if (b.Kind == "gap") return 8;
                if (b.Kind == "code")
                {
                    var f = CodeFont(baseFont);
                    int n = Wrap(g, b.Text.Replace("\r\n", "\n").TrimEnd('\n'), f, maxW - 20).Count;
                    return n * LineHeight(g, f) + 22;
                }
                var font = FontFor(b, baseFont);
                return TextLines(g, b, font, maxW).Count * LineHeight(g, font) + 4;
            }

            public static int DrawBlock(Graphics g, Block b, Font baseFont, int x, int y, int maxW, Palette p)
            {
                if (b.Kind == "gap") return 8;

                if (b.Kind == "code")
                {
                    var f = CodeFont(baseFont);
                    int lineHeight = LineHeight(g, f);
                    var lines = Wrap(g, b.Text.Replace("\r\n", "\n").TrimEnd('\n'), f, maxW - 20);
                    int h = lines.Count * lineHeight + 16;
                    var rect = new Rectangle(x, y, maxW, h);
                    Palette.FillRounded(g, p.Bg, rect, 8);
                    Palette.DrawRounded(g, p.Line, rect, 8, 1f);
                    int ty = y + 8;
                    using (var brush = new SolidBrush(p.Text))
                    {
                        foreach (var line in lines)
                        {
                            g.DrawString(line, f, brush, x + 10, ty);
                            ty += lineHeight;
                        }
                    }
                    return h + 6;
                }

                var font = FontFor(b, baseFont);
                int lineStep = LineHeight(g, font);
                var wrapped = TextLines(g, b, font, maxW);
                int textY = y;
                using (var brush = new SolidBrush(b.Kind == "quote" ? p.TextDim : p.Text))
                {
                    foreach (var line in wrapped)
                    {
                        g.DrawString(line, font, brush, x + Indent(b.Kind), textY);
                        textY += lineStep;
                    }
                }
                return wrapped.Count * lineStep + 4;
            }

            public static int LineHeight(Graphics graphics, Font font)
            {
                return (int)Math.Ceiling(font.GetHeight(graphics)) + 3;
            }

            private static List<string> TextLines(Graphics graphics, Block block, Font font, int width)
            {
                if (block.Kind == "plain") return Wrap(graphics, block.Text, font, width);
                string prefix = block.Kind == "bullet" ? "• " : block.Kind == "quote" ? "│ " : "";
                return Wrap(graphics, StripInline(prefix + block.Text), font, width - Indent(block.Kind));
            }

            private static int Indent(string kind)
            {
                if (kind == "bullet" || kind == "quote") return 10;
                if (kind == "ordered") return 14;
                return 0;
            }

            private static Font FontFor(Block b, Font baseFont)
            {
                if (b.Kind == "h1") return UiKit.CachedFont(baseFont.FontFamily.Name, baseFont.Size + 3, FontStyle.Bold);
                if (b.Kind == "h2") return UiKit.CachedFont(baseFont.FontFamily.Name, baseFont.Size + 1.5F, FontStyle.Bold);
                if (b.Kind == "quote") return UiKit.CachedFont(baseFont.FontFamily.Name, baseFont.Size, FontStyle.Italic);
                return baseFont;
            }

            private static Font CodeFont(Font baseFont) { return UiKit.CachedFont("Consolas", baseFont.Size - .5F, FontStyle.Regular); }

            private static string StripInline(string text)
            {
                // 绘制阶段先去掉行内标记字符（保持可读），链接显示为文本
                var t = Link.Replace(text, "$1");
                t = Bold.Replace(t, "$1");
                t = Italic.Replace(t, "$1");
                t = InlineCode.Replace(t, "$1");
                return t;
            }

            internal static List<string> Wrap(Graphics g, string text, Font font, int maxW)
            {
                var result = new List<string>();
                if (string.IsNullOrEmpty(text)) { result.Add(""); return result; }
                foreach (var para in text.Split('\n'))
                {
                    var cur = "";
                    var elements = System.Globalization.StringInfo.GetTextElementEnumerator(para);
                    while (elements.MoveNext())
                    {
                        string next = elements.GetTextElement();
                        string candidate = cur + next;
                        if (cur.Length > 0 && g.MeasureString(candidate, font).Width > maxW)
                        {
                            result.Add(cur);
                            cur = next;
                        }
                        else cur = candidate;
                    }
                    result.Add(cur);
                }
                return result;
            }
        }
    }
}
