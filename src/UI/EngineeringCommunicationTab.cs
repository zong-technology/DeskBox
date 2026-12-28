using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using DeskBox.AppServices;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Integration.OpcUa;

namespace DeskBox.UI
{
    internal sealed partial class EngineeringDataForm
    {
        private readonly CommunicationService communication = new CommunicationService();
        private readonly TextBox communicationPath = Input("工程内的通信资料文件", 227);
        private readonly TextBox communicationVersion = Input("通信资料版本", 85);
        private readonly TextBox communicationSheet = Input("通信资料工作表名称", 102);
        private readonly TextBox communicationFilter = Input("筛选点位、协议、设备、地址或 Tag ID", 147);
        private readonly ComboBox communicationEncoding = new ComboBox { Width = 100, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "通信资料文件编码" };
        private readonly ComboBox communicationBaseline = new ComboBox { Width = 108, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "差异基线版本" };
        private readonly ComboBox communicationCurrent = new ComboBox { Width = 108, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "当前浏览版本" };
        private readonly ListView communicationRows = Grid("通信点位", "点位", "协议", "设备", "离线地址／NodeId", "来源位置");
        private readonly TextBox communicationDetails = Detail("通信资料详情与诊断");
        private readonly List<CommunicationRevision> communicationRevisions = new List<CommunicationRevision>();
        private readonly TextBox opcEndpoint = Input("OPC UA 端点，例如 opc.tcp://主机:4840/路径", 236);
        private readonly CheckBox opcConsent = new CheckBox { Name = "opcua-consent", AutoSize = true,
            Text = "已获授权，允许匿名明文只读", Margin = new Padding(6, 7, 2, 0) };
        private Button opcRead, opcBrowse, opcSubscribe;
        private CancellationTokenSource opcWork;
        private bool showingOpcResult;
        private TabPage communicationTab;
        private Button communicationCommit, communicationRestore;
        private CommunicationPreview communicationPreview;
        private EngineeringDiff communicationDiff;
        private bool communicationLoaded, communicationRecovered, updatingVersions;
        private CommunicationRevision CurrentCommunication
        {
            get { return communicationCurrent.SelectedIndex < 0 ? null : communicationRevisions[communicationCurrent.SelectedIndex]; }
        }

        private TabPage CreateCommunicationTab()
        {
            var tab = new TabPage("通信资料") { Name = "engineering-communication-tab" };
            communicationVersion.Text = project.Version;
            communicationPath.Name = "communication-path";
            communicationVersion.Name = "communication-input-version";
            communicationRows.Name = "communication-records";
            communicationDetails.Name = "communication-details";
            communicationCurrent.Name = "communication-current";
            communicationBaseline.Name = "communication-baseline";
            communicationFilter.Name = "communication-filter";
            communicationRows.Columns[3].Width = 230;
            communicationDetails.WordWrap = true;
            communicationEncoding.Items.AddRange(EngineeringDocuments.TextEncodings.ToArray());
            communicationEncoding.SelectedIndex = 0;

            var source = Bar();
            source.Controls.AddRange(new Control[] { Caption("资料文件"), communicationPath });
            ActionButton(source, "选择…", ChooseCommunication);
            source.Controls.AddRange(new Control[] { Caption("新版本"), communicationVersion, Caption("工作表"), communicationSheet,
                Caption("编码"), communicationEncoding });
            ActionButton(source, "预览导入", PreviewCommunication).Name = "communication-preview";
            communicationCommit = ActionButton(source, "确认入册", SaveCommunication);
            communicationCommit.Name = "communication-commit";
            communicationCommit.Enabled = false;

            var versions = Bar();
            versions.Controls.AddRange(new Control[] { Caption("查看版本"), communicationCurrent, Caption("比较基线"), communicationBaseline });
            ActionButton(versions, "查看点位", ShowCurrentCommunication);
            ActionButton(versions, "比较版本", CompareCommunication).Name = "communication-compare";
            ActionButton(versions, "重新读取", () => LoadCommunication());
            communicationRestore = ActionButton(versions, "恢复台账…", RestoreCommunication);
            communicationRestore.Enabled = false;

            var actions = Bar();
            actions.Controls.AddRange(new Control[] { Caption("筛选点位"), communicationFilter });
            ActionButton(actions, "定位来源", LocateCommunication).Name = "communication-locate";
            ActionButton(actions, "解码样本…", DecodeCommunication);
            ActionButton(actions, "导出点位…", ExportCommunication);
            ActionButton(actions, "导出差异…", ExportCommunicationDiff);

            var online = Bar();
            opcEndpoint.Name = "opcua-endpoint";
            online.Controls.AddRange(new Control[] { Caption("OPC UA 端点"), opcEndpoint, opcConsent });
            opcRead = ActionButton(online, "读取选中值", () => QueryOpcUa(opcRead));
            opcRead.Name = "opcua-read";
            opcBrowse = ActionButton(online, "浏览下一级", () => QueryOpcUa(opcBrowse));
            opcBrowse.Name = "opcua-browse";
            opcSubscribe = ActionButton(online, "订阅 " + OpcUaReadClient.PublishLimit + " 帧", () => QueryOpcUa(opcSubscribe));
            opcSubscribe.Name = "opcua-subscribe";
            opcSubscribe.AccessibleDescription = "只订阅选中值，帧数含保活，可取消，结束后自动断开";
            online.Controls.Add(Caption("无签名或加密，禁止写入"));
            tabs.Deselected += delegate(object sender, TabControlEventArgs e)
            {
                if (e.TabPage == tab) ResetOpcUa();
            };
            opcEndpoint.TextChanged += delegate
            {
                bool hadResult = showingOpcResult;
                ResetOpcUa();
                if (hadResult) ShowCommunicationRecord();
            };
            opcConsent.CheckedChanged += delegate { UpdateOpcUaActions(); };

            communicationPath.TextChanged += delegate { ClearCommunicationPreview(); };
            communicationVersion.TextChanged += delegate { ClearCommunicationPreview(); };
            communicationSheet.TextChanged += delegate { ClearCommunicationPreview(); };
            communicationEncoding.SelectedIndexChanged += delegate { ClearCommunicationPreview(); };
            communicationCurrent.SelectedIndexChanged += delegate { if (!updatingVersions) ShowCurrentCommunication(); };
            communicationFilter.TextChanged += delegate { RenderCommunicationRows(); };
            communicationRows.SelectedIndexChanged += delegate { ResetOpcUa(); ShowCommunicationRecord(); };
            communicationRows.DoubleClick += delegate { LocateCommunication(); };
            Fill(tab, communicationRows, communicationDetails, online, actions, versions, source);
            ShowCurrentCommunication();
            return tab;
        }

        private void ResetOpcUa()
        {
            if (opcWork != null) opcWork.Cancel();
            if (showingOpcResult) { communicationDetails.Clear(); showingOpcResult = false; }
            opcConsent.Checked = false;
            UpdateOpcUaActions();
        }

        private void UpdateOpcUaActions()
        {
            if (opcRead == null) return;
            var row = SelectedCommunication;
            opcEndpoint.Enabled = work == null;
            opcConsent.Enabled = work == null && !communicationRecovered && communicationPreview == null &&
                communicationDiff == null && CurrentCommunication != null && row != null && row.Kind == "OPC UA" &&
                opcEndpoint.Text.Trim().Length > 0;
            opcRead.Enabled = opcBrowse.Enabled = opcSubscribe.Enabled = opcConsent.Enabled && opcConsent.Checked;
        }

        private void QueryOpcUa(Button action)
        {
            if (!action.Enabled || work != null || !opcConsent.Checked) return;
            var row = SelectedCommunication;
            var revision = CurrentCommunication;
            string endpoint = opcEndpoint.Text.Trim();
            bool read = action == opcRead;
            var consent = action == opcSubscribe ? new OpcUaSubscriptionConsent(project, revision.Id, row.Key,
                row.Fields["NodeId"], endpoint, opcConsent.Checked) : null;
            ResetOpcUa();
            ShowCommunicationRecord();
            CancellationTokenSource operation = null;
            Func<bool> sameTarget = () => CurrentCommunication == revision && SelectedCommunication == row &&
                endpoint == opcEndpoint.Text.Trim() && tabs.SelectedTab == communicationTab;
            Func<bool> pending = () => !IsDisposed && operation != null && operation == work &&
                !operation.IsCancellationRequested && project.SameScope(active()) && sameTarget();
            Action<string> display = text =>
            {
                showingOpcResult = true;
                communicationDetails.Text = text + "\r\n" + row.Key + " · " + row.Fields["NodeId"] + "\r\n" + endpoint;
            };
            var progress = new Progress<UaConnectionState>(state =>
            {
                if (!pending()) return;
                if (state == UaConnectionState.ChannelOpen) status.Text = "OPC UA 通道已打开，正在创建会话…";
                if (state == UaConnectionState.SessionCreated) status.Text = "正在激活匿名会话…";
                if (state == UaConnectionState.Active) status.Text = consent != null ? "正在订阅选中值（帧数含保活）…" :
                    action == opcBrowse ? "已连接，正在浏览…" : "已连接，正在读取…";
                if (state == UaConnectionState.Closing) status.Text = "正在关闭 OPC UA 会话…";
            });
            IProgress<string> updates = new Progress<string>(text =>
            {
                if (!pending()) return;
                display(text);
                status.Text = "OPC UA 订阅中，可取消。";
            });
            Run("连接 OPC UA（匿名明文）", token =>
            {
                if (consent != null) return SubscribeOpcUa(consent, token, progress, updates);
                if (read) return FormatSample(communication.ReadOpcUa(project, revision.Id, row.Key, endpoint, token, progress));
                var refs = communication.BrowseOpcUa(project, revision.Id, row.Key, endpoint, token, progress);
                return "下一级共 " + refs.Length + " 项" + (refs.Length > 500 ? "，仅展示前 500 项" : "") +
                    "\r\n" + string.Join("\r\n", refs.Take(500).Select(r => DisplayValue(r.BrowseName) + " · " + DisplayValue(r.NodeId)));
            }, text =>
            {
                if (!sameTarget()) { status.Text = "已断开。点位、版本或端点已变更，结果已丢弃。"; return; }
                display(text);
                status.Text = "OPC UA 单次诊断完成，已断开。结果仅在本次查看时显示。";
            });
            opcWork = operation = work;
        }

        private string SubscribeOpcUa(OpcUaSubscriptionConsent consent, CancellationToken token,
            IProgress<UaConnectionState> progress, IProgress<string> updates)
        {
            var frames = new List<string>();
            string summary = null;
            int samples = 0;
            communication.SubscribeOpcUa(consent, token, update =>
            {
                samples += update.Samples.Length;
                string frame = update.Samples.Length == 0 ? "保活 · 下一序列号 " + update.SequenceNumber :
                    "序列号 " + update.SequenceNumber + " · " + update.Samples.Length + " 项（新到旧）";
                frame += " · 发布 " + DisplayValue(update.PublishUtc);
                foreach (var sample in update.Samples.Reverse()) frame += "\r\n" + FormatSample(sample, 128);
                frames.Insert(0, frame);
                summary = "订阅 " + update.SubscriptionId + " · " + frames.Count + "/" + OpcUaReadClient.PublishLimit +
                    " 帧（含保活） · " + samples + " 项通知" + (update.MoreNotifications ? " · 服务端仍有待发通知" : "") +
                    "\r\n" + string.Join("\r\n", frames);
                updates.Report(summary);
            }, progress);
            return summary;
        }

        private static string FormatSample(UnifiedTag tag, int limit = int.MaxValue)
        {
            string value = DisplayValue(tag.Value);
            if (value.Length > limit) value = value.Substring(0, limit) + "…";
            return UaStatus.Describe(tag.StatusCode) + " · " + tag.Type + " · 值 " + value +
                "\r\n源时间 " + DisplayValue(tag.SourceUtc) +
                "\r\n服务器时间 " + DisplayValue(tag.ServerUtc) + "\r\n本地接收 " + DisplayValue(tag.TimestampUtc);
        }

        private static string DisplayValue(object value)
        {
            if (value == null) return "（无）";
            if (value is DateTime) return ((DateTime)value).ToString("O", CultureInfo.InvariantCulture);
            var array = value as object[];
            if (array != null) return "[" + string.Join(", ", array.Take(32).Select(DisplayValue)) + (array.Length > 32 ? ", …]" : "]");
            string text = value is byte[] ? Convert.ToBase64String((byte[])value) : Convert.ToString(value, CultureInfo.InvariantCulture);
            if (text.Length > 1024) text = text.Substring(0, 1024) + "…";
            return new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        }

        private void LoadCommunication(string selected = null)
        {
            Run("读取通信台账", token => communication.Read(project, token), state =>
            {
                communicationLoaded = true;
                communicationRecovered = state.Recovered;
                communicationRestore.Enabled = state.Recovered;
                updatingVersions = true;
                try
                {
                    communicationRevisions.Clear();
                    communicationRevisions.AddRange(state.Revisions);
                    communicationCurrent.Items.Clear();
                    communicationBaseline.Items.Clear();
                    foreach (var row in state.Revisions)
                    {
                        communicationCurrent.Items.Add(row.Document.Source.Version);
                        communicationBaseline.Items.Add(row.Document.Source.Version);
                    }
                    int index = state.Revisions.FindIndex(row => row.Id == selected);
                    communicationCurrent.SelectedIndex = index >= 0 ? index : state.Revisions.Count - 1;
                    communicationBaseline.SelectedIndex = state.Revisions.Count > 1 ? state.Revisions.Count - 2 : -1;
                }
                finally { updatingVersions = false; }
                ShowCurrentCommunication();
            });
        }

        private void ChooseCommunication()
        {
            if (work != null) return;
            using (var dialog = new OpenFileDialog { InitialDirectory = project.Root, CheckFileExists = true,
                Filter = "通信工程表|*.csv;*.tsv;*.xlsx" })
                if (dialog.ShowDialog(this) == DialogResult.OK) communicationPath.Text = dialog.FileName;
        }

        private void PreviewCommunication()
        {
            if (work != null) return;
            var enteredPath = communicationPath.Text.Trim();
            var version = communicationVersion.Text;
            var sheetName = communicationSheet.Text;
            var charset = communicationEncoding.Text;
            if (enteredPath.Length == 0) { status.Text = "请选择或输入项目内的通信资料文件。"; return; }
            ShowCurrentCommunication();
            Run("校验通信资料", token => communication.Preview(project, Path.IsPathRooted(enteredPath) ? enteredPath : Path.Combine(project.Root, enteredPath),
                version, token, sheetName, charset), draft =>
            {
                if (enteredPath != communicationPath.Text.Trim() || version != communicationVersion.Text || sheetName != communicationSheet.Text ||
                    charset != communicationEncoding.Text) { status.Text = "导入输入已修改，请重新预览。"; return; }
                communicationPreview = draft;
                var doc = draft.Document;
                bool invalid = doc.Issues.Any(issue => issue.Blocking);
                communicationCommit.Enabled = !communicationRecovered && !invalid && doc.Records.Count > 0;
                RenderCommunicationRows();
                communicationDetails.Text = SourceHeader(doc.Source) + "\r\n\r\n" + Issues(doc.Issues);
                status.Text = "预览 " + doc.Records.Count + " 项 · " + doc.Issues.Count + " 条诊断" +
                    (invalid ? " · 请修正来源后重新预览" : communicationRecovered ? " · 恢复台账后可保存" : " · 确认后写入新版本");
            });
        }

        private void SaveCommunication()
        {
            var draft = communicationPreview;
            if (!communicationCommit.Enabled || draft == null || work != null) return;
            Run("保存通信资料版本", token => communication.Commit(project, draft, token), row =>
            {
                ClearCommunicationPreview();
                LoadCommunication(row.Id);
            }, publishCommitted: true);
        }

        private void ClearCommunicationPreview()
        {
            if (communicationPreview != null) ShowCurrentCommunication();
        }

        private void ShowCurrentCommunication()
        {
            communicationPreview = null;
            communicationDiff = null;
            communicationCommit.Enabled = false;
            RenderCommunicationRows();
            var version = CurrentCommunication;
            communicationDetails.Text = version == null
                ? "当前项目没有通信资料。选用工程内的 CSV、TSV 或 XLSX，填写版本后预览。\r\n"
                + "必填列 PointId、Protocol、Device。Modbus 另填 UnitId、Table、Offset（零基）及 Width，OPC UA 另填 NodeId。"
                : SourceHeader(version.Document.Source) + "\r\n" + "导入人 " + version.Actor
                + "\r\n\r\n" + Issues(version.Document.Issues);
            status.Text = communicationRecovered ? "已读取上一版备份。恢复前禁止保存。" :
                version == null ? "等待导入通信资料。" : "历史版本 " + version.Document.Source.Version + " · " + version.Document.Records.Count + " 项";
        }

        private void RenderCommunicationRows()
        {
            ResetOpcUa();
            string query = communicationFilter.Text.Trim();
            var headers = communicationDiff == null ? new[] { "点位", "协议", "设备", "离线地址／NodeId", "来源位置" } :
                new[] { "点位", "变更状态", "变更字段", "旧值 → 新值", "来源位置" };
            for (int i = 0; i < headers.Length; i++) communicationRows.Columns[i].Text = headers[i];
            if (communicationDiff != null)
            {
                var changes = communicationDiff.Changes.Where(row => (row.Key + " " + row.Field + " " + row.State + " " + ChangeLabel(row.State))
                    .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                Rows(communicationRows, changes.Take(500).Select(row => Entry(row, row.Key, ChangeLabel(row.State),
                        row.Field, row.Before + " → " + row.After, row.BeforeLocation + " → " + row.AfterLocation)));
                ShowFilterResult(query, changes.Count);
                return;
            }
            var doc = communicationPreview != null ? communicationPreview.Document : CurrentCommunication == null ? null : CurrentCommunication.Document;
            var matching = doc == null ? new List<EngineeringRecord>() : doc.Records.Where(row =>
                (row.Name + " " + row.Kind + " " + row.Parent + " " + Address(row) + " " + row.Fields["TagId"])
                    .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            Rows(communicationRows, matching.Take(500).Select(row => Entry(row, row.Name, row.Kind, row.Parent, Address(row), row.Location)));
            ShowFilterResult(query, matching.Count);
        }

        private void ShowFilterResult(string query, int count)
        {
            if (count > 500) status.Text = "符合 " + count + " 项，显示前 500 项。可继续缩小筛选范围。";
            else if (query.Length > 0) status.Text = count == 0 ? "没有匹配项。可清除筛选条件。" : "符合 " + count + " 项。";
        }

        private static string ChangeLabel(string state)
        {
            return state == "added" ? "新增" : state == "removed" ? "删除" : "修改";
        }

        private static string Address(EngineeringRecord row)
        {
            return row.Kind == "OPC UA" ? row.Fields["NodeId"] :
                row.Fields["UnitId"] + " / " + row.Fields["Table"] + " / " + row.Fields["Offset"] + " × " + row.Fields["Width"];
        }

        private EngineeringRecord SelectedCommunication
        {
            get { return communicationRows.SelectedItems.Count == 0 ? null : communicationRows.SelectedItems[0].Tag as EngineeringRecord; }
        }

        private void ShowCommunicationRecord()
        {
            var row = SelectedCommunication;
            if (row != null)
            {
                var doc = communicationPreview == null ? CurrentCommunication.Document : communicationPreview.Document;
                communicationDetails.Text = SourceHeader(doc.Source) + "\r\n原文位置 " + row.Location + "\r\n\r\n"
                    + string.Join("\r\n", row.Fields.Where(pair => pair.Value.Length > 0).Select(pair => pair.Key + " = " + pair.Value))
                    + "\r\n\r\n" + Issues(doc.Issues);
            }
            else if (communicationDiff != null && communicationRows.SelectedItems.Count > 0)
            {
                var change = (EngineeringDelta)communicationRows.SelectedItems[0].Tag;
                communicationDetails.Text = change.Key + " · " + ChangeLabel(change.State) + " · " + change.Field + "\r\n" +
                    communicationDiff.Before.Document + " · " + change.BeforeLocation + "\r\n" + change.Before + "\r\n\r\n" +
                    communicationDiff.After.Document + " · " + change.AfterLocation + "\r\n" + change.After;
            }
        }

        private void CompareCommunication()
        {
            var revised = CurrentCommunication;
            int baseline = communicationBaseline.SelectedIndex;
            if (revised == null || baseline < 0 || baseline == communicationCurrent.SelectedIndex)
            { status.Text = "请选择不同的比较基线和浏览版本。"; return; }
            var before = communicationRevisions[baseline].Id;
            var after = revised.Id;
            Run("比较通信版本", token => communication.Compare(project, before, after, token), diff =>
            {
                if (CurrentCommunication != revised || communicationBaseline.SelectedIndex != baseline) return;
                communicationPreview = null;
                communicationCommit.Enabled = false;
                communicationDiff = diff;
                RenderCommunicationRows();
                communicationDetails.Text = EngineeringDocuments.Summarize(diff, 120);
                status.Text = "新增 " + diff.Added + " · 删除 " + diff.Removed + " · 修改 " + diff.Modified;
            });
        }

        private void LocateCommunication()
        {
            var row = SelectedCommunication;
            var revision = CurrentCommunication;
            if (row == null || revision == null || communicationPreview != null)
            { status.Text = "请先在已保存版本中选择点位。"; return; }
            Run("核对原始来源", token => communication.Locate(project, revision.Id, row.Key, token),
                text => { if (CurrentCommunication == revision && SelectedCommunication == row) communicationDetails.Text = text; });
        }

        private void DecodeCommunication()
        {
            var row = SelectedCommunication;
            if (work != null) return;
            if (row == null || row.Fields["ByteOrder"].Length == 0) { status.Text = "请先选择指定字节序的 Modbus FLOAT32 点位。"; return; }
            using (var dialog = new EngineeringFieldsForm("解码采集到的两个寄存器", new[] { "第一个字", "第二个字" }, new[] { "", "" }))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var result = CommunicationService.DecodeFloat(row, dialog.Values[0], dialog.Values[1]);
                    communicationDetails.AppendText("\r\n离线样本 · " + row.Fields["ByteOrder"] + " · FLOAT32 = " + result.ToString("G9", CultureInfo.InvariantCulture));
                }
                catch (Exception error) { status.Text = "解码失败 · " + error.Message; }
            }
        }

        private void ExportCommunication()
        {
            var revision = CurrentCommunication;
            if (revision == null || communicationPreview != null) { status.Text = "请选择已保存的版本。"; return; }
            var file = SavePath("Excel|*.xlsx|CSV|*.csv", "通信点位.xlsx");
            if (file != null) Run("导出通信点位", token => { communication.Export(project, revision.Id, file, token); return file; },
                saved => status.Text = "已导出 · " + saved, publishCommitted: true);
        }

        private void ExportCommunicationDiff()
        {
            var diff = communicationDiff;
            if (diff == null) { status.Text = "请先比较两个版本。"; return; }
            var file = SavePath("JSON 差异报告|*.json", "通信资料差异.json");
            if (file != null) Run("导出通信差异", token => { EngineeringDocuments.ExportDiff(project, diff, file, token); return file; },
                saved => status.Text = "已导出 · " + saved, publishCommitted: true);
        }

        private void RestoreCommunication()
        {
            if (!communicationRecovered || work != null || MessageBox.Show(this, "从上一版恢复当前项目的通信台账？损坏原件将保留。",
                "恢复通信台账", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Run("恢复通信台账", token => { communication.Restore(project, token); return true; }, saved => LoadCommunication(), publishCommitted: true);
        }

        private static string SourceHeader(EngineeringSource source)
        {
            return source.Document + " · 版本 " + source.Version + "\r\nSHA-256 " + source.Sha256;
        }
    }
}
