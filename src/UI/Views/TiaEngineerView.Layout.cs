using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DeskBox.Core;
using DeskBox.Engineering.Tia;

namespace DeskBox.UI.Views
{
    public sealed partial class TiaEngineerView
    {
        private Panel navigationPane, assistantPane, outputPane, outputPages, codeInspector, composer;
        private Splitter navigationDivider, assistantDivider, outputDivider;
        private DarkButton toggleAssistant, toggleTree, toggleOutput;
        private DarkButton moreProjectActions, toggleReferences, closeComposer, toggleEditorTools;
        private FlowLayoutPanel editorTools;
        private Panel editorBody;
        private Control[] secondaryProjectActions;
        private TableLayoutPanel referenceSplit;
        private bool shortWindow, projectActionsExpanded, readingReferences, composingRequirement, editorToolsOpen;
        private event Action<bool> ShortLayoutChanged;
        private event Action HardwareLoaded;
        private int selectedOutput;
        private DarkButton[] outputTabs;
        private RichTextBox history, validationSummary, blockDetails;
        private Label projectHeading, connectionStatus, contextDetails, editorStatus, diagnosisCount, navigationEmpty, modeStatus, composerTarget, assistantStage;
        private Control diagnosticPage;
        private readonly ToolTip workbenchTips = new ToolTip { ShowAlways = true };
        private bool compact, compactAssistant, v20Checked, v20Discovered;

        private void BuildWorkbenchLayout(FlowLayoutPanel toolbar, Action configureModel, params Control[] primaryActions)
        {
            Header.Hide();
            if (Store.Settings.TiaLayoutVersion == 0)
            {
                if (Store.Settings.TiaLogHeight == 152) Store.Settings.TiaLogHeight = new AppSettings().TiaLogHeight;
                Store.Settings.TiaLayoutVersion = 1;
            }
            navigationPane = BuildProjectNavigation();
            assistantPane = BuildAssistant();
            composer = BuildComposer(configureModel);
            outputPane = BuildOutputPane();
            navigationDivider = new Splitter { Name = "tia-tree-divider", Dock = DockStyle.Left, Width = TiaWorkbenchStyle.RailGap };
            assistantDivider = new Splitter { Name = "tia-assistant-divider", Dock = DockStyle.Right, Width = TiaWorkbenchStyle.RailGap };
            outputDivider = new Splitter { Name = "tia-log-divider", Dock = DockStyle.Bottom,
                Height = TiaWorkbenchStyle.Pixels(this, TiaWorkbenchStyle.RailGap), MinExtra = TiaWorkbenchStyle.Pixels(this, 205) };
            var workArea = new Panel { Dock = DockStyle.Fill, Name = "tia-work-area" };
            workArea.Controls.AddRange(new Control[] { tabs, outputDivider, outputPane });
            var shell = new Panel { Dock = DockStyle.Fill, Name = "tia-workbench-zones" };
            shell.Controls.AddRange(new Control[] { workArea, assistantDivider, assistantPane, navigationDivider, navigationPane });

            toggleAssistant = Button("收起助手", ToggleAssistant, false);
            toggleAssistant.Name = "tia-toggle-assistant";
            var reset = Button("恢复默认布局", ResetLayout, false);
            reset.Name = "tia-reset-layout";
            toolbar.Controls.AddRange(new Control[] { toggleAssistant, reset });
            secondaryProjectActions = toolbar.Controls.Cast<Control>().Except(primaryActions).ToArray();
            moreProjectActions = Button("更多工程操作", () => { projectActionsExpanded = !projectActionsExpanded; LayoutWorkbench(); }, false);
            moreProjectActions.Name = "tia-more-project-actions";
            toolbar.Controls.Add(moreProjectActions);
            toolbar.Controls.SetChildIndex(moreProjectActions, primaryActions.Length);
            toolbar.Name = "tia-project-actions";
            toolbar.Padding = new Padding(8, 2, 8, 4);
            FormatCombo(mode);
            FormatCombo(cpu);
            Body.Controls.AddRange(new Control[] { shell, composer, toolbar, BuildContextBar() });
            Body.SizeChanged += delegate { LayoutWorkbench(); };
            navigationDivider.SplitterMoved += delegate
            {
                Store.Settings.TiaTreeWidth = Clamp(LayoutUnits(navigationPane.Width), 154, 420);
                SaveLayout();
            };
            assistantDivider.SplitterMoved += delegate
            {
                if (compact) Store.Settings.TiaAssistantHeight = Clamp(LayoutUnits(assistantPane.Height), 178, 350);
                else Store.Settings.TiaAssistantWidth = Clamp(LayoutUnits(assistantPane.Width), 300, 520);
                SaveLayout();
            };
            outputDivider.SplitterMoved += delegate
            {
                Store.Settings.TiaLogHeight = Clamp(LayoutUnits(outputPane.Height), TiaWorkbenchStyle.MinimumOutputHeight, 300);
                SaveLayout();
            };
            LayoutWorkbench();
        }

        private Control BuildContextBar()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = TiaWorkbenchStyle.Pixels(this, TiaWorkbenchStyle.ContextHeight), Name = "tia-context-bar" };
            var title = Heading("TIA AI 工程师");
            title.Dock = DockStyle.Left;
            title.Width = TiaWorkbenchStyle.Pixels(this, 176);
            title.Font = UiKit.CachedFont("Microsoft YaHei UI", 14, FontStyle.Bold);
            projectHeading = Caption("");
            projectHeading.Name = "tia-project-heading";
            projectHeading.Dock = DockStyle.Fill;
            projectHeading.TextAlign = ContentAlignment.BottomLeft;
            projectHeading.Font = UiKit.CachedFont("Microsoft YaHei UI", 11, FontStyle.Bold);
            modeStatus = Caption("");
            modeStatus.Dock = DockStyle.Bottom;
            modeStatus.Height = TiaWorkbenchStyle.Pixels(this, 20);
            modeStatus.TextAlign = ContentAlignment.MiddleLeft;
            var project = new Panel { Dock = DockStyle.Fill, Padding = new Padding(2, 0, 8, 0) };
            project.Controls.AddRange(new Control[] { projectHeading, modeStatus });
            connectionStatus = Caption("");
            connectionStatus.Name = "tia-connection-status";
            connectionStatus.Dock = DockStyle.Right;
            connectionStatus.Width = TiaWorkbenchStyle.Pixels(this, 195);
            connectionStatus.TextAlign = ContentAlignment.MiddleCenter;
            toggleTree = Button("收起导航", () => { Store.Settings.TiaTreeCollapsed = !Store.Settings.TiaTreeCollapsed; SaveLayout(); }, false);
            toggleTree.Name = "tia-toggle-tree";
            toggleOutput = Button("收起输出", () => { Store.Settings.TiaLogCollapsed = !Store.Settings.TiaLogCollapsed; SaveLayout(); }, false);
            toggleOutput.Name = "tia-toggle-output";
            foreach (var button in new[] { toggleTree, toggleOutput })
            {
                button.Dock = DockStyle.Right;
                button.Width = TiaWorkbenchStyle.Pixels(this, 92);
            }
            header.Padding = new Padding(TiaWorkbenchStyle.Pixels(this, DesignTokens.Space8), TiaWorkbenchStyle.Pixels(this, 5), TiaWorkbenchStyle.Pixels(this, DesignTokens.Space8), TiaWorkbenchStyle.Pixels(this, 5));
            header.Controls.AddRange(new Control[] { project, title, connectionStatus, toggleOutput, toggleTree });
            return header;
        }

        private Panel BuildProjectNavigation()
        {
            var pane = new Panel { Name = "tia-tree-pane", Dock = DockStyle.Left, Width = 260, Padding = new Padding(6, 0, 6, 4) };
            navigationEmpty = Caption("未加载工程对象\r\n\r\n使用上方「打开导出资料」或「读取 .ap20 副本」开始。");
            navigationEmpty.Dock = DockStyle.Fill;
            navigationEmpty.TextAlign = ContentAlignment.TopLeft;
            navigationEmpty.AutoEllipsis = false;
            navigationEmpty.Padding = new Padding(10, 12, 10, 0);
            tree.Visible = false;
            pane.Controls.AddRange(new Control[] { tree, navigationEmpty, treeQuery, Heading("工程导航") });
            tree.Font = UiKit.CachedFont("Microsoft YaHei UI", 10.5f, FontStyle.Regular);
            tree.ItemHeight = TiaWorkbenchStyle.Pixels(this, 24);
            tree.ShowNodeToolTips = true;
            tree.BorderStyle = BorderStyle.None;
            treeQuery.Height = TiaWorkbenchStyle.Pixels(this, TiaWorkbenchStyle.ToolbarHeight);
            tree.BeforeExpand += delegate(object sender, TreeViewCancelEventArgs e)
            {
                var items = e.Node.Tag as System.Collections.Generic.List<PlcObject>;
                if (items == null) return;
                e.Node.Tag = null;
                e.Node.Nodes.Clear();
                PopulateTree(e.Node, items);
            };
            treeQuery.Inner.AccessibleName = "搜索工程对象";
            treeQuery.Inner.TextChanged += delegate { RefreshTree(); };
            treeQuery.KeyPressed += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter || tree.Nodes.Count == 0) return;
                e.SuppressKeyPress = true;
                tree.Focus();
            };
            return pane;
        }

        private Panel BuildAssistant()
        {
            var pane = new Panel { Name = "tia-assistant-pane", Dock = DockStyle.Right, Width = 350, Padding = new Padding(8, 0, 8, 5) };
            contextDetails = Caption("");
            contextDetails.Name = "tia-context-details";
            contextDetails.Height = TiaWorkbenchStyle.Pixels(this, 68);
            contextDetails.TextAlign = ContentAlignment.TopLeft;
            contextDetails.Padding = new Padding(6, 5, 4, 4);
            assistant.TabStop = false;
            assistant.Margin = Padding.Empty;
            assistantStage = Caption("");
            assistantStage.Name = "tia-assistant-stage";
            assistantStage.Font = UiKit.CachedFont("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            assistantStage.Padding = new Padding(TiaWorkbenchStyle.Pixels(this, 6), 0, 0, 0);
            voiceAccess.Dock = DockStyle.Bottom;
            voiceAccess.CheckedChanged += delegate { if (voiceAccess.Checked) voiceScope = DeskBox.Ai.AiEnvironment.Token; };
            var content = BuildAssistantContent();
            pane.Controls.AddRange(new Control[] { content, voiceAccess, assistantStage, contextDetails, Heading("AI 工程师") });
            return pane;
        }

        private Panel BuildComposer(Action configureModel)
        {
            int gap = TiaWorkbenchStyle.Pixels(this, DesignTokens.Space8);
            int row = TiaWorkbenchStyle.Pixels(this, 31);
            var pane = new Panel { Dock = DockStyle.Bottom, Name = "tia-composer", Padding = new Padding(gap, 2, gap, gap),
                Height = TiaWorkbenchStyle.Pixels(this, 118) };
            composerTarget = Caption("");
            composerTarget.Name = "tia-composer-target";
            composerTarget.Dock = DockStyle.Fill;
            composerTarget.TextAlign = ContentAlignment.MiddleLeft;
            var metadata = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            metadata.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53));
            metadata.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47));
            modelStatus.Dock = DockStyle.Fill;
            modelStatus.TextAlign = ContentAlignment.MiddleRight;
            metadata.Controls.Add(composerTarget, 0, 0);
            metadata.Controls.Add(modelStatus, 1, 0);
            closeComposer = Button("收起输入", () =>
            {
                composingRequirement = false;
                LayoutComposerAndEditor();
                editor.Focus();
            }, false);
            closeComposer.Dock = DockStyle.Right;
            closeComposer.Name = "tia-close-composer";
            var composerHeader = new Panel { Dock = DockStyle.Top, Height = TiaWorkbenchStyle.Pixels(this, 25) };
            composerHeader.Controls.AddRange(new Control[] { metadata, closeComposer });

            var actionsPanel = new Panel { Dock = DockStyle.Right, Width = TiaWorkbenchStyle.Pixels(this, 192), Padding = new Padding(gap, 0, 0, 0) };
            var secondary = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = row, ColumnCount = 2, RowCount = 1,
                Margin = Padding.Empty };
            secondary.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            secondary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53));
            secondary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47));
            var more = new DarkButton("更多操作") { AccessibleName = "更多需求操作", Font = generate.Font };
            more.Name = "tia-composer-more";
            BindComposerMenu(more, configureModel);
            more.Dock = DockStyle.Fill;
            more.Margin = new Padding(gap, 0, 0, 0);
            cancel.Dock = DockStyle.Fill;
            cancel.Margin = Padding.Empty;
            secondary.Controls.Add(cancel, 0, 0);
            secondary.Controls.Add(more, 1, 0);
            generate.Dock = DockStyle.Top;
            generate.Height = row;
            actionsPanel.Controls.AddRange(new Control[] { generate, secondary });

            useProjectContext.Dock = DockStyle.Bottom;
            useProjectContext.Height = TiaWorkbenchStyle.Pixels(this, 21);
            useProjectContext.CheckedChanged += delegate { UpdateComposerTarget(); };
            pane.Controls.AddRange(new Control[] { requirement, actionsPanel, useProjectContext, composerHeader });
            requirement.Enter += delegate
            {
                composingRequirement = true;
                requirement.BackColor = UiKit.Mix(Palette.PanelAlt, Palette.Accent, 0.15);
            };
            requirement.Leave += delegate { requirement.BackColor = Palette.PanelAlt; };
            return pane;
        }

        private void BindComposerMenu(DarkButton button, Action configureModel)
        {
            var menu = MenuBuilder.Create(Palette);
            var load = MenuBuilder.Item("添加工程资料", () => RunAction(() => { var files = SelectExports(); if (files != null) LoadExports(files, true); }));
            var retry = MenuBuilder.Item("重生成上次需求", () => RunAction(() => SubmitRequirement(submittedRequirement, consumeInput: false)));
            menu.Opening += delegate
            {
                load.Enabled = operation == null;
                retry.Enabled = operation == null && !string.IsNullOrWhiteSpace(submittedRequirement);
            };
            menu.Items.AddRange(new ToolStripItem[] { MenuBuilder.Item("保存需求草稿", () => RunAction(SaveRequirement)),
                MenuBuilder.Item("填入示例", FillExample), retry, load });
            var resetConversation = MenuBuilder.Item("新工程对话", ResetEngineeringConversation);
            menu.Items.Add(resetConversation);
            menu.Opening += delegate { resetConversation.Enabled = operation == null; };
            if (configureModel != null) menu.Items.Add(MenuBuilder.Item("配置 AI 服务商", () => RunAction(configureModel)));
            button.ContextMenuStrip = menu;
            button.Disposed += delegate { menu.Dispose(); };
            button.Click += delegate { menu.Show(button, new Point(0, 0), ToolStripDropDownDirection.AboveLeft); };
        }

        private void BuildProgrammingPage()
        {
            var page = new TabPage("程序编辑") { Padding = new Padding(5, 4, 5, 4) };
            editorTools = Bar();
            editorTools.Controls.AddRange(new Control[] { Button("保存 SCL", ExportScl), Button("静态检查草稿", CheckDraft), Button("查找 SCL", FindCode),
                Button("撤销", UndoCode), Button("替换 SCL", ReplaceCode), Button("匹配括号", MatchBracket), Button("高亮", Highlight),
                scaleName, Button("载入缩放模板", Scale) });
            blockDetails = TextArea("程序信息");
            blockDetails.TabStop = false;
            blockDetails.Margin = Padding.Empty;
            codeInspector = new Panel { Dock = DockStyle.Right, Width = TiaWorkbenchStyle.Pixels(this, 238), Padding = new Padding(8, 0, 0, 0), Name = "tia-block-inspector" };
            codeInspector.Controls.AddRange(new Control[] { blockDetails, Heading("程序信息") });
            editorBody = new Panel { Dock = DockStyle.Fill };
            editorBody.Controls.AddRange(new[] { BuildCodeEditor(), codeInspector });
            editorStatus = Caption("");
            editorStatus.Dock = DockStyle.Fill;
            editorStatus.Name = "tia-editor-status";
            toggleEditorTools = Button("编辑工具", () =>
            {
                composingRequirement = false;
                editorToolsOpen = !editorToolsOpen;
                LayoutComposerAndEditor();
                if (!editorToolsOpen) editor.Focus();
            }, false);
            toggleEditorTools.Dock = DockStyle.Right;
            toggleEditorTools.Name = "tia-editor-tools";
            foreach (var command in editorTools.Controls.OfType<DarkButton>())
                command.Click += delegate
                {
                    if (!editorToolsOpen) return;
                    editorToolsOpen = false;
                    LayoutComposerAndEditor();
                    if (tabs.SelectedIndex == 0) editor.Focus();
                };
            var statusRow = new Panel { Dock = DockStyle.Bottom, Height = TiaWorkbenchStyle.Pixels(this, 26) };
            statusRow.Controls.AddRange(new Control[] { editorStatus, toggleEditorTools });
            var content = new Panel { Dock = DockStyle.Fill };
            content.Controls.AddRange(new Control[] { editorBody, editorTools });
            page.Controls.AddRange(new Control[] { content, statusRow });
            page.SizeChanged += delegate { codeInspector.Visible = page.ClientSize.Width >= TiaWorkbenchStyle.Pixels(this, 750); };
            codeInspector.Visible = false;
            AddWorkbenchPage(page, "选中一个程序块创建草稿，或载入模板。仅在副本审批后执行工程写入。");
            editor.SelectionChanged += delegate { UpdateEditorStatus(); };
            editor.TextChanged += delegate { UpdateEditorStatus(); RefreshPageStates(); RefreshValidation(); };
            editor.ReadOnlyChanged += delegate { UpdateEditorStatus(); RefreshPageStates(); };
            editor.Enter += delegate
            {
                composingRequirement = false;
                if (compact) compactAssistant = false;
                if (composer != null) LayoutWorkbench();
            };
        }

        private Panel BuildOutputPane()
        {
            var pane = new Panel { Name = "tia-log-pane", Dock = DockStyle.Bottom, Height = TiaWorkbenchStyle.Pixels(this, new AppSettings().TiaLogHeight) };
            var toolbar = Bar();
            toolbar.WrapContents = false;
            toolbar.Padding = new Padding(0, 1, 0, 1);
            toolbar.AutoSize = false;
            toolbar.Height = TiaWorkbenchStyle.Pixels(this, TiaWorkbenchStyle.ToolbarHeight);
            outputTabs = new[] { "操作结果", "诊断", "操作日志" }.Select((name, index) => Button(name, () => OpenOutput(index), false)).ToArray();
            foreach (var button in outputTabs) { button.Height = TiaWorkbenchStyle.Pixels(this, 32); toolbar.Controls.Add(button); }
            diagnosisCount = Caption("无诊断记录");
            diagnosisCount.Name = "tia-diagnosis-count";
            diagnosisCount.AutoSize = true;
            diagnosisCount.Margin = new Padding(10, 8, 0, 0);
            toolbar.Controls.Add(diagnosisCount);
            history = TextArea("工程操作日志");
            history.Text = "开始工程任务后会在此记录步骤和结果。" + Environment.NewLine;
            diagnosticPage = BuildValidationPanel();
            outputPages = new Panel { Dock = DockStyle.Fill };
            outputPages.Controls.AddRange(new[] { output, diagnosticPage, history });
            pane.Controls.AddRange(new Control[] { outputPages, toolbar });
            foreach (var list in new[] { diagnosticList, referenceGraph, hardwareInventory, networkLinks, variableGrid }) StyleDetails(list);
            StyleDetails(lineChanges, false);
            SelectOutput(0);
            return pane;
        }

        private Label Heading(string title)
        {
            var header = Caption(title);
            header.Height = TiaWorkbenchStyle.Pixels(this, 34);
            header.Font = UiKit.CachedFont("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
            header.TextAlign = ContentAlignment.MiddleLeft;
            return header;
        }

        private int LayoutUnits(int pixels) { return (int)Math.Round(pixels * 96.0 / TiaWorkbenchStyle.LogicalDpi(this)); }
        private static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }

        private void LayoutWorkbench()
        {
            var settings = Store.Settings;
            int width = LayoutUnits(Body.DisplayRectangle.Width), height = LayoutUnits(Body.DisplayRectangle.Height);
            bool useShortLayout = height < 720;
            if (shortWindow != useShortLayout)
            {
                shortWindow = useShortLayout;
                ShortLayoutChanged(shortWindow);
            }
            bool foldProjectActions = shortWindow && width < 1200;
            if (!foldProjectActions) projectActionsExpanded = false;
            moreProjectActions.Visible = foldProjectActions;
            moreProjectActions.Text = moreProjectActions.AccessibleName = projectActionsExpanded ? "收起更多操作" : "更多工程操作";
            foreach (var action in secondaryProjectActions) action.Visible = !foldProjectActions || projectActionsExpanded;
            LayoutComposerAndEditor();
            LayoutReferencePanel();
            bool narrow = width < TiaWorkbenchStyle.CompactWidth;
            if (narrow != compact) compactAssistant = false;
            compact = narrow;
            bool assistantOpen = !settings.TiaAssistantCollapsed && (!compact || compactAssistant);
            bool treeOpen = !settings.TiaTreeCollapsed;
            navigationPane.Width = TiaWorkbenchStyle.Pixels(this, Clamp(settings.TiaTreeWidth, compact ? 154 : 240, compact ? 185 : Math.Min(420, width - (assistantOpen ? 750 : 435))));
            navigationDivider.MinSize = TiaWorkbenchStyle.Pixels(this, compact ? 154 : 240);
            navigationDivider.MinExtra = TiaWorkbenchStyle.Pixels(this, TiaWorkbenchStyle.MinimumCodeWidth + (!compact && assistantOpen ? 306 : 0));
            navigationPane.Visible = navigationDivider.Visible = treeOpen;
            assistantPane.Dock = assistantDivider.Dock = compact ? DockStyle.Bottom : DockStyle.Right;
            if (compact)
            {
                assistantDivider.Height = TiaWorkbenchStyle.Pixels(this, TiaWorkbenchStyle.RailGap);
                assistantDivider.MinSize = TiaWorkbenchStyle.Pixels(this, 178);
                assistantDivider.MinExtra = TiaWorkbenchStyle.Pixels(this, 235);
                assistantPane.Height = TiaWorkbenchStyle.Pixels(this, Clamp(settings.TiaAssistantHeight, 178, Math.Min(350, height - 390)));
            }
            else
            {
                assistantDivider.Width = TiaWorkbenchStyle.Pixels(this, TiaWorkbenchStyle.RailGap);
                assistantDivider.MinSize = TiaWorkbenchStyle.Pixels(this, 300);
                assistantDivider.MinExtra = TiaWorkbenchStyle.Pixels(this, TiaWorkbenchStyle.MinimumCodeWidth) + (treeOpen ? navigationPane.Width : 0);
                assistantPane.Width = TiaWorkbenchStyle.Pixels(this, Clamp(settings.TiaAssistantWidth, 300, Math.Min(520, width - (treeOpen ? LayoutUnits(navigationPane.Width) : 0) - TiaWorkbenchStyle.MinimumCodeWidth)));
            }
            assistantPane.Visible = assistantDivider.Visible = assistantOpen;
            contextDetails.Visible = !compact;
            outputPages.Visible = outputDivider.Visible = !settings.TiaLogCollapsed;
            int outputLimit = compact
                ? Math.Min(tabs.SelectedIndex == 0 ? 92 : assistantOpen ? 106 : 156, height / 4)
                : Math.Min(300, Math.Max(92, height < 690 ? height / 5 : height / 3));
            // The diagnostic filter, column header and at least one complete row must fit together.
            int minimum = selectedOutput == 1 ? 148 : TiaWorkbenchStyle.MinimumOutputHeight;
            outputDivider.MinSize = TiaWorkbenchStyle.Pixels(this, minimum);
            outputPane.Height = TiaWorkbenchStyle.Pixels(this, settings.TiaLogCollapsed ? TiaWorkbenchStyle.ToolbarHeight : Clamp(settings.TiaLogHeight, minimum, outputLimit));
            toggleTree.Text = treeOpen ? "收起导航" : "展开导航";
            toggleAssistant.Text = assistantOpen ? "收起助手" : "展开助手";
            toggleOutput.Text = settings.TiaLogCollapsed ? "展开输出" : "收起输出";
            foreach (var button in new[] { toggleTree, toggleAssistant, toggleOutput }) button.AccessibleName = button.Text;
        }

        private void LayoutComposerAndEditor()
        {
            if (composer == null) return;
            bool open = !shortWindow || operation != null || (tabs.SelectedIndex == 0 && composingRequirement);
            composer.Visible = open;
            closeComposer.Visible = shortWindow;
            closeComposer.Enabled = operation == null;
            bool tight = LayoutUnits(Body.DisplayRectangle.Height) < 600;
            if (!tight || open || tabs.SelectedIndex != 0) editorToolsOpen = false;
            toggleEditorTools.Visible = tight;
            toggleEditorTools.Enabled = operation == null;
            toggleEditorTools.Text = toggleEditorTools.AccessibleName = editorToolsOpen ? "返回代码" : "编辑工具";
            editorTools.AutoSize = !tight;
            editorTools.AutoScroll = tight;
            editorTools.Dock = tight ? DockStyle.Fill : DockStyle.Top;
            editorTools.Visible = !tight || editorToolsOpen;
            editorBody.Visible = !editorToolsOpen;
        }

        private void SaveLayout() { LayoutWorkbench(); Store.SaveSettingsOnly(); }

        private void ToggleAssistant()
        {
            Store.Settings.TiaAssistantCollapsed = assistantPane.Visible;
            if (compact) compactAssistant = !Store.Settings.TiaAssistantCollapsed;
            SaveLayout();
        }

        private void ResetLayout()
        {
            var defaults = new AppSettings();
            var settings = Store.Settings;
            settings.TiaTreeWidth = defaults.TiaTreeWidth;
            settings.TiaAssistantWidth = defaults.TiaAssistantWidth;
            settings.TiaLogHeight = defaults.TiaLogHeight;
            settings.TiaAssistantHeight = defaults.TiaAssistantHeight;
            settings.TiaTreeCollapsed = settings.TiaAssistantCollapsed = settings.TiaLogCollapsed = false;
            compactAssistant = false;
            SaveLayout();
        }

        private void SelectOutput(int index)
        {
            selectedOutput = index;
            output.Visible = index == 0;
            diagnosticPage.Visible = index == 1;
            history.Visible = index == 2;
            for (int i = 0; i < outputTabs.Length; i++) { outputTabs[i].Primary = i == index; outputTabs[i].Invalidate(); }
        }

        private void OpenOutput(int index)
        {
            SelectOutput(index);
            if (Store.Settings.TiaLogCollapsed)
            {
                Store.Settings.TiaLogCollapsed = false;
                SaveLayout();
            }
            else LayoutWorkbench();
        }

        private void UpdateEditorStatus()
        {
            if (editorStatus == null) return;
            int position = editor.SelectionStart, line = editor.GetLineFromCharIndex(position);
            int column = position - Math.Max(0, editor.GetFirstCharIndexFromLine(line)) + 1;
            editorStatus.Text = "SCL   ·   行 " + (line + 1) + "   列 " + column + "   ·   " + (editor.ReadOnly ? "只读" : "可编辑") + "   ·   " + editor.TextLength + " 字符";
            if (editor.SelectionLength > 0) editorStatus.Text += "   ·   已选 " + editor.SelectionLength;
        }

        private void UndoCode()
        {
            if (!editor.ReadOnly && editor.CanUndo) editor.Undo();
            editor.Focus();
        }

        internal void FocusWorkbenchSearch()
        {
            if (editor.Focused) { RunAction(FindCode); return; }
            if (Store.Settings.TiaTreeCollapsed)
            {
                Store.Settings.TiaTreeCollapsed = false;
                SaveLayout();
            }
            treeQuery.Inner.Focus();
            treeQuery.Inner.SelectAll();
        }

        private void UpdateWorkbenchContext()
        {
            if (projectHeading == null) return;
            var target = programmingTarget;
            projectHeading.Text = target != null ? target.Source.Name : programmingSource != null ? programmingSource.Name : liveProject != null ? snapshot.Name : snapshot == null ? "未加载工程" : "当前资料待重新读取";
            modeStatus.Text = (target == null ? liveProject == null ? "未绑定" :
                (cpu.SelectedIndex > 0 ? Convert.ToString(cpu.SelectedItem) : "请选择 PLC") + "  ·  工程只读" : Known(target.Cpu) + "  ·  " + ScopeLabel(target) + (target.ObjectName.Length == 0 ? "" : "  ·  " + target.ObjectName) +
                (target.Source.Native ? "  ·  离线副本" : "  ·  本机草稿")) + "  ·  " + PhaseLabel(phase);
            workbenchTips.SetToolTip(projectHeading, projectHeading.Text);
            workbenchTips.SetToolTip(modeStatus, modeStatus.Text);
            UpdateComposerTarget();
            workbenchTips.SetToolTip(modelStatus, modelStatus.Text);
            string tiaStatus = liveProject != null ? liveStatus : inspected != null ? "V20 已读副本" :
                discoveryReported || !v20Checked ? liveStatus : v20Discovered ? "V20 接口已发现" : "V20 接口未就绪";
            connectionStatus.Text = tiaStatus + Environment.NewLine + mcpStatus;
            workbenchTips.SetToolTip(connectionStatus, connectionStatus.Text);
            if (liveProject != null) workbenchTips.SetToolTip(projectHeading, liveProject.Path + " · PID " + liveProject.ProcessId);
            connectionStatus.ForeColor = inspected != null ? TiaWorkbenchStyle.Success(Palette) : v20Checked && !v20Discovered ? TiaWorkbenchStyle.Warning(Palette) : Palette.TextDim;
            var objectName = selected == null ? "未选中对象" : selected.Name;
            var origin = snapshot == null ? "未绑定工程资料" : snapshot.Origin;
            contextDetails.Text = liveProject != null && target == null ? liveProject.Path + "\r\n" + objectName + "\r\n工程只读 · 独立副本需重新绑定" : target == null ? "当前编程目标 · 未绑定\r\n" + origin + " · " + objectName + "\r\n请选择绑定，或生成通用 SCL 草稿。" :
                "当前编程目标 · " + target.Source.Origin + "\r\n" + Known(target.Cpu) + "  ·  " + ScopeLabel(target) + "\r\n" + (target.ObjectName.Length == 0 ? "未选择单个对象" : target.ObjectName);
            workbenchTips.SetToolTip(contextDetails, TargetSummary(target));
            var detail = selected == null ? "在工程树中选择程序块或变量。" : selected.Name + "\r\n\r\n" + selected.Kind + "   " + selected.Language +
                "\r\n" + selected.Source + "\r\n" + selected.DataType + " " + selected.Address + "\r\n\r\n" + selected.Interface;
            if (blockDetails.Text != detail) blockDetails.Text = detail;
            RefreshPageStates();
            RefreshValidation();
        }

        private void UpdateComposerTarget()
        {
            if (composerTarget == null) return;
            var target = programmingTarget;
            composerTarget.Text = target == null ? "工程需求   ·   通用 SCL 草稿" : "工程需求   ·   " + target.Source.Name +
                " / " + Known(target.Cpu) + (useProjectContext.Checked && Store.Settings.AiFileAccess ? "   ·   已授权引用" : "   ·   隔离草稿");
            workbenchTips.SetToolTip(composerTarget, composerTarget.Text);
        }

        private void AppendOperation(string action)
        {
            if (history.TextLength > 21000) history.Text = history.Text.Substring(history.TextLength - 16000);
            history.AppendText(DateTime.Now.ToString("HH:mm:ss") + "   " + action + Environment.NewLine);
        }

        // Measure the bounded inventory once per import. Resizing only stretches
        // the last column and never drops the part of a path that identifies it.
        private static int MeasureAssetColumns(ListView list)
        {
            int gap = TiaWorkbenchStyle.Pixels(list, 14);
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            for (int i = 0; i < list.Columns.Count; i++)
            {
                var column = list.Columns[i];
                int width = list.Items.Cast<ListViewItem>().Select(row => row.SubItems[i].Text)
                    .Concat(new[] { column.Text }).Distinct(StringComparer.Ordinal)
                    .Max(text => TextRenderer.MeasureText(text, list.Font, Size.Empty, flags).Width) + gap;
                if (i == list.Columns.Count - 1) return width;
                column.Width = width;
            }
            return 0;
        }

        private void StyleDetails(ListView list, bool fitLast = true)
        {
            var finalColumn = list.Columns[list.Columns.Count - 1];
            int minimumWidth = finalColumn.Width;
            Action fit = delegate
            {
                int otherColumns = list.Columns.Cast<ColumnHeader>().Take(list.Columns.Count - 1).Sum(column => column.Width);
                int width = Math.Max(minimumWidth, list.ClientSize.Width - otherColumns - SystemInformation.VerticalScrollBarWidth);
                if (finalColumn.Width != width) finalColumn.Width = width;
            };
            if (fitLast) list.ClientSizeChanged += delegate { fit(); };
            if (list == hardwareInventory || list == networkLinks)
                HardwareLoaded += delegate
                {
                    minimumWidth = MeasureAssetColumns(list);
                    fit();
                };
            list.OwnerDraw = true;
            if (fitLast) list.Font = UiKit.CachedFont("Microsoft YaHei UI", 10.5f, FontStyle.Regular);
            list.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
            {
                using (var fill = new SolidBrush(Palette.HeaderBg)) e.Graphics.FillRectangle(fill, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, list.Font, Rectangle.Inflate(e.Bounds, -4, 0), Palette.TextDim,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            };
            list.DrawItem += delegate(object sender, DrawListViewItemEventArgs e) { e.DrawDefault = list.View != System.Windows.Forms.View.Details; };
            list.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e)
            {
                var background = e.Item.Selected ? Palette.Hover : e.ItemIndex % 2 == 0 ? Palette.CardBg : Palette.Panel;
                using (var fill = new SolidBrush(background)) e.Graphics.FillRectangle(fill, e.Bounds);
                var text = e.SubItem.Text;
                var color = list == lineChanges ? e.Item.ForeColor : list == diagnosticList && e.ColumnIndex == 0
                    ? (text == "错误" ? TiaWorkbenchStyle.Error(Palette) : text == "警告" ? TiaWorkbenchStyle.Warning(Palette) : Palette.TextDim) : Palette.Text;
                TextRenderer.DrawText(e.Graphics, text, list.Font, Rectangle.Inflate(e.Bounds, -4, 0), color,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            };
        }

        private void ApplyWorkbenchPalette(Palette palette)
        {
            if (projectHeading == null) return;
            foreach (Control surface in new Control[] { projectHeading.Parent.Parent, projectHeading.Parent, navigationPane, assistantPane, outputPane, codeInspector, composer })
                surface.BackColor = palette.HeaderBg;
            contextDetails.BackColor = palette.Panel;
            assistantStage.BackColor = palette.PanelAlt;
            UpdateAssistantStage();
            editor.BackColor = TiaWorkbenchStyle.EditorBackground(palette);
            foreach (var box in new[] { blockDetails, history, validationSummary }) { box.BackColor = palette.CardBg; box.ForeColor = palette.Text; }
            foreach (var divider in new[] { navigationDivider, assistantDivider, outputDivider }) divider.BackColor = palette.Bg;
            tabs.Colors = palette;
            tabs.Font = UiKit.CachedFont("Microsoft YaHei UI", 10.5f, FontStyle.Regular);
            tabs.FitLabels();
            tabs.Invalidate();
            ApplyPagePalette();
            UpdateWorkbenchContext();
        }
    }
}
