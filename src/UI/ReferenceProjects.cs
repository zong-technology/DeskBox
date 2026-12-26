using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DeskBox.Core;
using DeskBox.Engineering;
using DeskBox.UI.Views;

namespace DeskBox.UI
{
    public partial class ReferenceWorkspace
    {
        private static readonly string[][] PrimaryLaunchers = {
            new[] { "TIA Portal", "SIMATIC STEP 7", "TIA Portal", "tia" },
            new[] { "WinCC", "工程组态", "WinCC", "wincc" },
            new[] { "DeltaV", "DCS 工程工具", "DeltaV", "deltav" },
            new[] { "Kepware", "OPC 服务器", "Kepware OPC UA", "kepware" }
        };

        private void Photo(Graphics graphics,Rectangle bounds,int alpha=60)
        {
            if(_factory==null||bounds.Width<=0||bounds.Height<=0)return;float scale=Math.Max(bounds.Width/(float)_factory.Width,bounds.Height/(float)_factory.Height);float width=bounds.Width/scale,height=bounds.Height/scale;graphics.DrawImage(_factory,bounds,new RectangleF((_factory.Width-width)/2,(_factory.Height-height)/2,width,height),GraphicsUnit.Pixel);using(var brush=new SolidBrush(Color.FromArgb(alpha,3,16,26)))graphics.FillRectangle(brush,bounds);
        }
        private bool _addingProject;

        private async void AddProject()
        {
            if (_addingProject) return;
            _addingProject = true;
            const string title = "新建工程项目";
            string failure = "创建项目失败";
            try
            {
                string root;
                using (var chooser = new FolderBrowserDialog { Description = "关联真实工程项目目录" })
                {
                    if (chooser.ShowDialog(this) != DialogResult.OK) return;
                    if (string.IsNullOrWhiteSpace(chooser.SelectedPath)) return;
                    root = Path.GetFullPath(chooser.SelectedPath);
                }
                if (_projects.Items.Any(p => p.MatchesRoot(root)))
                {
                    MessageBox.Show(this, "该目录已关联项目，请选择其他目录。", title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                var name = Path.GetFileName(root);
                while (true)
                {
                    name = Prompt.Input(this, title, "项目名称", name, _p);
                    if (string.IsNullOrWhiteSpace(name)) return;
                    name = name.Trim();
                    if (!_projects.Items.Any(p => string.Equals((p.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase))) break;
                    MessageBox.Show(this, "项目名称已存在，请换一个名称。", title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                var kind = Prompt.Input(this, title, "项目类型", "其他", _p);
                if (string.IsNullOrWhiteSpace(kind)) return;
                var choice = MessageBox.Show(this,
                    "创建后立即执行账号云同步吗？\n是：同步账号下所有待同步数据。\n否：先保存到本地，仍沿用现有自动同步设置。",
                    title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (choice == DialogResult.Cancel) return;

                failure = "新建项目";
                _projects.Add(name, root, kind.Trim());
                if (choice != DialogResult.Yes) return;

                failure = "项目已保存，但云同步失败";
                var previousSync = _cloud.LastSyncedAt;
                await _cloud.SyncNow();
                if (!IsDisposed && (_cloud.LastSyncedAt == previousSync ||
                    !(_cloud.Status ?? "").StartsWith("CLOUD ONLINE", StringComparison.Ordinal)))
                    MessageBox.Show(this, "项目已保存到本地。请在移动同步页检查同步状态。\n" + _cloud.Status,
                        title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                if (!IsDisposed) MessageBox.Show(this, failure + "：" + global::DeskBox.AppLog.Redact(ex.Message), title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { _addingProject = false; }
        }
        private DarkList _projectFiles;
        private void RefreshProjectFiles(){var p=CurrentProject();var rows=new List<ListRow>();if(p!=null)try{rows=Directory.EnumerateFileSystemEntries(p.Root).Where(_projects.Context.CanAccessPath).Take(300).Select(path=>new{Path=path,Info=new FileInfo(path),Dir=Directory.Exists(path)}).Select(x=>new ListRow{Cells=new[]{Path.GetFileName(x.Path),x.Dir?"文件夹":x.Info.Extension.ToUpperInvariant(),x.Dir?"—":(x.Info.Length/1024d).ToString("0.#")+" KB",File.GetLastWriteTime(x.Path).ToString("yyyy-MM-dd HH:mm")},Tag=x.Path}).ToList();}catch(Exception ex){_status.Text="读取项目目录失败："+ex.Message;}if(_projectFiles!=null)_projectFiles.SetRows(rows);}
        private void LaunchEngineeringTool(string name)
        {
            var file = Path.Combine(AppPaths.DataDir, "engineering-launchers.json");
            var entries = Json.Load<Dictionary<string, string>>(file, new Dictionary<string, string>());
            string path;
            if (!entries.TryGetValue(name, out path) || !File.Exists(path))
            {
                using (var chooser = new OpenFileDialog { Title = "为 " + name + " 选择本机程序或快捷方式",
                    Filter = "程序或快捷方式|*.exe;*.lnk", CheckFileExists = true })
                {
                    if (chooser.ShowDialog(this) != DialogResult.OK) return;
                    path = chooser.FileName;
                    entries[name] = path;
                    Json.SaveAtomic(file, entries);
                }
            }
            try
            {
                using (var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })) { }
                _status.Text = "已请求启动 " + name;
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                _status.Text = name + " 启动失败 · " + error.Message;
            }
        }

        private void AddEngineeringLaunchers(FlowLayoutPanel toolbar)
        {
            var label = TextLabel("工程软件", 9.5f, true, _p.TextDim);
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.Size = new Size(TextRenderer.MeasureText(label.Text, label.Font).Width + WorkbenchPixels(8), WorkbenchPixels(34));
            label.Margin = new Padding(0, 0, WorkbenchPixels(4), 0);
            toolbar.Controls.Add(label);
            foreach (var entry in PrimaryLaunchers)
            {
                string target = entry[2];
                var launcher = Button(entry[0], () => LaunchEngineeringTool(target), false, 94);
                launcher.Name = "engineering-launch-" + entry[3];
                launcher.AccessibleName = "启动 " + entry[0];
                _railTips.SetToolTip(launcher, "启动配置的 " + entry[0] + "，首次使用时选择程序或快捷方式。");
                toolbar.Controls.Add(launcher);
            }
        }
        private static double Finite(string text){double value;if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||double.IsNaN(value)||double.IsInfinity(value))throw new ArgumentException("请输入有限的有效数值");return value;}
    }
}
