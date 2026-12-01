using System;
using System.Drawing;
using System.Windows.Forms;
using DeskBox.Automation;
using DeskBox.Engineering;

namespace DeskBox.UI
{
    internal static class ProjectWorkflowForm
    {
        internal static bool Create(IWin32Window owner, WorkflowEngine engine, ProjectContext project, Func<ProjectContext> current)
        {
            using (var form = new Form { Name = "project-workflow-form", Text = "新建项目工作流 · " + project.Name,
                StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Font, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false })
            {
                var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    ColumnCount = 2, Padding = new Padding(12), Dock = DockStyle.Fill };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                var name = Field(layout, 0, "流程名称", "project-workflow-name", "工程文件清单");
                var pattern = Field(layout, 1, "文件名规则", "project-workflow-pattern", "*");
                var output = Field(layout, 2, "项目相对输出路径", "project-workflow-output", "工程文件清单.txt");
                var status = new Label { Name = "project-workflow-form-status", AutoSize = true, UseMnemonic = false,
                    MaximumSize = new Size(450, 0), Text = "查找项目根目录的文件，预演后可将清单保存为新的 .txt 文件。" };
                layout.Controls.Add(status, 0, 3);
                layout.SetColumnSpan(status, 2);
                var create = new Button { Text = "创建", Name = "project-workflow-form-save", AutoSize = true };
                var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
                var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
                actions.Controls.AddRange(new Control[] { cancel, create });
                layout.Controls.Add(actions, 0, 4);
                layout.SetColumnSpan(actions, 2);
                form.Controls.Add(layout);
                form.AcceptButton = create;
                form.CancelButton = cancel;
                create.Click += (sender, args) =>
                {
                    try
                    {
                        if (!project.SameScope(current())) throw new InvalidOperationException("当前工程已切换，请重新打开配置。");
                        engine.CreateProjectWorkflow(project, name.Text, pattern.Text, output.Text);
                        form.DialogResult = DialogResult.OK;
                    }
                    catch (Exception error) { status.Text = error.Message; }
                };
                return form.ShowDialog(owner) == DialogResult.OK;
            }
        }

        private static TextBox Field(TableLayoutPanel layout, int row, string title, string name, string value)
        {
            var input = new TextBox { Name = name, AccessibleName = title, Text = value, Width = 270 };
            layout.Controls.Add(new Label { Text = title, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            layout.Controls.Add(input, 1, row);
            return input;
        }
    }
}
