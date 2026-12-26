using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DeskBox.Core;

namespace DeskBox.Engineering
{
    public class EngineerWorkspace
    {
        public string Id = "";
        public string Name = "";
        public string Root = "";
        public string Kind = "PLC";
        public string Customer = "";
        public string System = "";
        public string Number = "";
        public string Equipment = "";
        public string Plc = "";
        public string Dcs = "";
        public string Hmi = "";
        public string Stage = "";
        public string PlcPath = "";
        public string DcsPath = "";
        public string ValidationPath = "";
        public string EngineeringVersion = "";
        public string CurrentTaskId = "";
        public bool AllowExternalAi;
        public string Protocol = "";
        public string Owner = "";
        public string Start = "";
        public string Deadline = "";
        public string Risk = "medium";
        public string Notes = "";
        public Dictionary<string, double> StageProgress = DefaultProgress();
        public Dictionary<string, double> StageWeights = DefaultWeights();
        public bool Pinned = true;
        public bool Archived;
        public long CreatedAt;
        public long LastOpenedAt;
        public long UpdatedAt;
        public List<ValidationStep> ValidationSteps;

        internal bool MatchesRoot(string fullPath)
        {
            if (string.IsNullOrWhiteSpace(Root)) return false;
            try { return string.Equals(ProjectContext.NormalizePath(Root), ProjectContext.NormalizePath(fullPath), ProjectContext.PathComparison); }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (PathTooLongException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }

        public static Dictionary<string, double> DefaultProgress()
        {
            return new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { { "Design", 0 }, { "PLC", 0 }, { "DCS", 0 }, { "HMI", 0 }, { "FAT", 0 }, { "SAT", 0 }, { "Validation", 0 }, { "Delivery", 0 } };
        }

        public static Dictionary<string, double> DefaultWeights()
        {
            return new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { { "Design", 10 }, { "PLC", 20 }, { "DCS", 15 }, { "HMI", 10 }, { "FAT", 15 }, { "SAT", 10 }, { "Validation", 15 }, { "Delivery", 5 } };
        }
    }

    public class WorkspaceStore
    {
        private readonly object _lock = new object();
        private List<EngineerWorkspace> _items;
        private CurrentProjectState _state;
        private string FilePath { get { return Path.Combine(AppPaths.DataDir, "engineering-workspaces.json"); } }
        private string StateFile { get { return Path.Combine(AppPaths.DataDir, "engineering-current.json"); } }
        public event Action Changed;
        public string RecoveryNotice { get; private set; }

        // Raw rows live only for the duration of a write, including unlisted legacy rows.
        private List<Dictionary<string, object>> _rows;

        public WorkspaceStore()
        {
            WithWorkspaceLock(ReloadLocked);
            _rows = null;
        }

        private void ReloadLocked()
        {
            if (Directory.Exists(FilePath)) throw new IOException("项目列表文件路径被目录占用。");
            string original;
            _items = ReadWithBackup(FilePath, new List<EngineerWorkspace>(), out original);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in _items)
                if (item != null && !string.IsNullOrWhiteSpace(item.Id) && !ids.Add(item.Id))
                    throw new InvalidDataException("项目 ID 重复，请核对项目列表或恢复备份。");

            if (original != null)
            {
                var rows = Json.FromJson<List<Dictionary<string, object>>>(original);
                if (rows == null || rows.Count != _items.Count)
                    throw new InvalidDataException("无法安全读取项目原始记录，请核对备份。");
                BindLegacyIds(rows, original, ids);
                _rows = rows;
            }
            else _rows = new List<Dictionary<string, object>>();
            _items = _items.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Root)).ToList();
            foreach (var item in _items) Normalize(item);
            _state = ReadWithBackup(StateFile, new CurrentProjectState(), out original);
        }

        // Apply the requested operation to fresh data. Never publish a caller's cached list.
        private void Mutate(Func<bool> change)
        {
            bool notify = false;
            lock (_lock)
            {
                WithWorkspaceLock(() =>
                {
                    var items = _items;
                    var state = _state;
                    try
                    {
                        ReloadLocked();
                        notify = change() || state.CurrentId != _state.CurrentId || state.Unbound != _state.Unbound;
                    }
                    catch
                    {
                        _items = items;
                        _state = state;
                        throw;
                    }
                    finally { _rows = null; }
                });
            }
            if (notify) Raise();
        }

        // The desktop and sync host can open the same profile concurrently.
        private static void WithWorkspaceLock(Action action)
        {
            using (var gate = new Mutex(false, "DeskBox.EngineeringWorkspaces"))
            {
                try { gate.WaitOne(); }
                catch (AbandonedMutexException ex) { AppLog.Write("warn", "silent", "WorkspaceStore.cs " + ex.Message); }
                try
                {
                    if (Path.DirectorySeparatorChar == '\\') action();
                    else
                    {
                        // Mono's named mutex is process-local on Unix. Lock a stable sibling,
                        // since replacing either JSON file would change its inode.
                        Directory.CreateDirectory(AppPaths.DataDir);
                        using (var file = new FileStream(AppPaths.File("engineering-workspaces.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
                        {
                            for (int retry = 0; ; retry++)
                            {
                                try { file.Lock(0, 1); break; }
                                catch (IOException) { if (retry >= 500) throw; Thread.Sleep(10); }
                            }
                            action();
                        }
                    }
                }
                finally { gate.ReleaseMutex(); }
            }
        }

        private void BindLegacyIds(List<Dictionary<string, object>> rows, string original, HashSet<string> ids)
        {
            var missing = Enumerable.Range(0, _items.Count).Where(i => _items[i] != null
                && !string.IsNullOrWhiteSpace(_items[i].Root) && string.IsNullOrWhiteSpace(_items[i].Id)).ToList();
            if (missing.Count == 0) return;

            // Patch the original rows before filtering or normalization, preserving extension fields.
            bool recovered = !File.Exists(FilePath);
            string source = recovered ? FilePath + ".bak" : FilePath;
            if (missing.Any(i => rows[i] == null)) throw new InvalidDataException("项目记录缺失。");
            var assigned = new Dictionary<int, string>();
            foreach (int i in missing)
            {
                var row = rows[i];
                string key = row.Keys.SingleOrDefault(k => string.Equals(k, "Id", StringComparison.OrdinalIgnoreCase)) ?? "Id";
                if (row.ContainsKey(key) && !string.IsNullOrWhiteSpace(Convert.ToString(row[key])))
                    throw new IOException("项目 ID 已变化，请重新加载。");
                object legacy;
                string id = row.TryGetValue("ProjectId", out legacy) ? legacy as string : null;
                if (string.IsNullOrWhiteSpace(id))
                {
                    do { id = NewProjectId(); } while (!ids.Add(id));
                }
                else if (!ids.Add(id)) throw new InvalidDataException("旧项目 ID 重复，无法安全绑定。");
                row[key] = assigned[i] = id;
            }

            var bound = Json.FromJson<List<EngineerWorkspace>>(Json.ToJson(rows));
            if (bound == null || assigned.Any(pair => bound[pair.Key].Id != pair.Value))
                throw new InvalidDataException("项目 ID 无法验证。");

            // Keep a separate rollback copy that subsequent .bak rotations cannot replace.
            File.Copy(source, FilePath + ".pre-id-" + Guid.NewGuid().ToString("N") + ".bak", false);
            if (File.ReadAllText(source) != original) throw new IOException("项目列表已变化，请重新加载。");
            Json.SaveAtomic(FilePath, rows, false, recovered);
            _items = bound;
        }

        private static string NewProjectId() { return "ws_" + Guid.NewGuid().ToString("N").Substring(0, 10); }

        public List<EngineerWorkspace> Items { get { lock (_lock) return _items.OrderBy(x => x.Archived).ThenByDescending(x => x.Pinned).ThenByDescending(x => x.LastOpenedAt).ToList(); } }
        public EngineerWorkspace Current { get { lock (_lock) return FindCurrent(); } }
        public ProjectContext Context { get { lock (_lock) { var current = FindCurrent(); return current == null ? null : new ProjectContext(current, _items); } } }

        internal ProjectContext ContextFor(string id)
        {
            lock (_lock)
            {
                var project = _items.FirstOrDefault(item => item.Id == id);
                return project == null ? null : new ProjectContext(project, _items);
            }
        }

        private EngineerWorkspace FindCurrent()
        {
            if (_state.Unbound) return null;
            return _items.FirstOrDefault(item => item.Id == _state.CurrentId)
                ?? _items.OrderByDescending(item => item.Pinned).ThenByDescending(item => item.LastOpenedAt).FirstOrDefault();
        }

        private T ReadWithBackup<T>(string path, T fallback, out string original) where T : class
        {
            original = File.Exists(path) ? File.ReadAllText(path) : null;
            var saved = original == null ? null : Json.FromJson<T>(original);
            if (saved != null) return saved;
            original = File.Exists(path + ".bak") ? File.ReadAllText(path + ".bak") : null;
            var previous = original == null ? null : Json.FromJson<T>(original);
            if (previous == null) original = null;
            if (File.Exists(path))
            {
                var notice = Path.GetFileName(path) + (previous == null ? " 无法读取，无可用备份" : " 无法读取，已恢复到上一版");
                RecoveryNotice = string.IsNullOrEmpty(RecoveryNotice) ? notice : RecoveryNotice + "；" + notice;
                AppLog.Write("warn", "project", notice);
                try
                {
                    // Keep the damaged copy before the next successful write replaces it.
                    File.Move(path, path + ".bad-" + Guid.NewGuid().ToString("N"));
                }
                catch (IOException ex) { AppLog.Write("warn", "project", "损坏文件保留失败：" + ex.Message); }
                catch (UnauthorizedAccessException ex) { AppLog.Write("warn", "project", "损坏文件保留无权限：" + ex.Message); }
            }
            return previous ?? fallback;
        }

        public EngineerWorkspace Add(string name, string root, string kind)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) throw new DirectoryNotFoundException("工作区目录不存在：" + root);
            var full = ProjectContext.NormalizePath(root);
            EngineerWorkspace item = null;
            Exception selectionError = null;
            Mutate(() =>
            {
                var existing = _items.FirstOrDefault(x => x.MatchesRoot(full));
                if (existing != null) { item = existing; return false; }
                string id;
                do { id = NewProjectId(); } while (_items.Any(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)));
                item = new EngineerWorkspace { Id = id, Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(full) : name.Trim(), Root = full, Kind = string.IsNullOrWhiteSpace(kind) ? "PLC" : kind, CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
                item.UpdatedAt = item.CreatedAt;
                _items.Add(item);
                _rows.Add(Json.FromJson<Dictionary<string, object>>(Json.ToJson(item)));
                Json.SaveAtomic(FilePath, _rows, true);
                try { SaveCurrentLocked(item.Id); }
                catch (Exception ex) { selectionError = ex; }
                return true;
            });
            if (selectionError != null)
                throw new InvalidOperationException("项目已保存，但无法保存当前项目：" + selectionError.Message, selectionError);
            return item;
        }

        public void Remove(string id)
        {
            Mutate(() =>
            {
                var index = _items.FindIndex(item => item.Id == id);
                if (index < 0) return false;
                _rows.Remove(RowFor(id));
                _items.RemoveAt(index);
                Json.SaveAtomic(FilePath, _rows, true);
                return true;
            });
        }

        public void SetCurrent(string id)
        {
            Mutate(() =>
            {
                if (!string.IsNullOrEmpty(id) && !_items.Any(x => x.Id == id)) return false;
                return SaveCurrentLocked(id);
            });
        }

        private bool SaveCurrentLocked(string id)
        {
            if (Directory.Exists(StateFile)) throw new IOException("当前项目文件路径被目录占用。");
            var next = new CurrentProjectState { CurrentId = id ?? "", Unbound = string.IsNullOrEmpty(id) };
            if (_state.CurrentId == next.CurrentId && _state.Unbound == next.Unbound) return false;
            Json.SaveAtomic(StateFile, next, true);
            _state = next;
            return true;
        }

        public void SaveContext(string id, string stage, string plcPath, string dcsPath, string validationPath,
            string version, string currentTaskId, bool allowExternalAi)
        {
            Mutate(() =>
            {
                var changed = _items.FirstOrDefault(item => item.Id == id);
                if (changed == null) throw new InvalidOperationException("项目已不存在。");
                var scope = new ProjectContext(changed, _items);
                changed.PlcPath = CheckProjectPath(scope, plcPath);
                changed.DcsPath = CheckProjectPath(scope, dcsPath);
                changed.ValidationPath = CheckProjectPath(scope, validationPath);
                changed.Stage = (stage ?? "").Trim();
                changed.EngineeringVersion = (version ?? "").Trim();
                changed.CurrentTaskId = (currentTaskId ?? "").Trim();
                changed.AllowExternalAi = allowExternalAi;
                changed.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                SaveLocked(id, new { changed.PlcPath, changed.DcsPath, changed.ValidationPath, changed.Stage,
                    changed.EngineeringVersion, changed.CurrentTaskId, changed.AllowExternalAi, changed.UpdatedAt });
                return true;
            });
        }

        private static string CheckProjectPath(ProjectContext scope, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            var full = Path.GetFullPath(path.Trim());
            if (!scope.CanAccessPath(full) || (!File.Exists(full) && !Directory.Exists(full)))
                throw new ArgumentException("请选择项目目录内存在的文件或文件夹：" + full);
            return full;
        }

        public void SetStageProgress(string id, string stage, double percent)
        {
            Mutate(() =>
            {
                var x = _items.FirstOrDefault(i => i.Id == id);
                if (x == null) return false;
                var key = x.StageProgress.Keys.FirstOrDefault(k => string.Equals(k, stage, StringComparison.OrdinalIgnoreCase));
                if (key == null) throw new ArgumentException("未知工程阶段：" + stage);
                x.StageProgress[key] = Math.Max(0, Math.Min(100, percent));
                x.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                SaveLocked(id, new { x.StageProgress, x.UpdatedAt });
                return true;
            });
        }

        public void SaveValidation(string id, List<ValidationStep> steps, string start, string end, string notes, string root)
        {
            ValidationProgress.CheckDates(start, end);
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException("项目目录不存在：" + root);
            var full = ProjectContext.NormalizePath(root);
            var expected = ValidationProgress.Create();
            if (steps == null || steps.Count != expected.Count || expected.Any(x => steps.Count(y => y.Id == x.Id) != 1)) throw new ArgumentException("验证流程节点不完整或重复");
            foreach (var step in steps)
            {
                if (step.Percent.HasValue && (double.IsNaN(step.Percent.Value) || double.IsInfinity(step.Percent.Value) || step.Percent < 0 || step.Percent > 100)) throw new ArgumentException(step.Name + "：进度必须为 0–100 或 N/A");
                if(double.IsNaN(step.Weight)||double.IsInfinity(step.Weight)||step.Weight<0||step.Weight>1000000)throw new ArgumentException(step.Name+"：权重应在0–1000000之间，0表示不计入总进度");
                ValidationProgress.CheckDates(step.Start, step.End);
            }
            Mutate(() =>
            {
                var project = _items.FirstOrDefault(x => x.Id == id);
                if (project == null) throw new ArgumentException("项目已不存在");
                if (_items.Any(x => x.Id != id && x.MatchesRoot(full))) throw new ArgumentException("此目录已绑定其他项目");
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var saved = new List<ValidationStep>();
                foreach (var definition in expected)
                {
                    var value = steps.First(x => x.Id == definition.Id);
                    var old = project.ValidationSteps == null ? null : project.ValidationSteps.FirstOrDefault(x => x.Id == value.Id);
                    bool changed = old == null || old.Percent != value.Percent || old.Weight != value.Weight || old.Start != value.Start || old.End != value.End || old.Notes != value.Notes;
                    saved.Add(new ValidationStep { Id = definition.Id, Name = definition.Name, Percent = value.Percent, Weight=value.Weight, Start = value.Start ?? "", End = value.End ?? "", Notes = value.Notes ?? "", UpdatedAt = changed ? now : old.UpdatedAt });
                }
                project.ValidationSteps = saved; project.Start = start; project.Deadline = end; project.Notes = notes; project.Root = full; project.UpdatedAt = now;
                SaveLocked(id, new { project.ValidationSteps, project.Start, project.Deadline, project.Notes, project.Root, project.UpdatedAt });
                return true;
            });
        }
        public void ApplyMobileProject(DeskBox.Sync.MobileProjectDto value)
        {
            if (value == null) return;
            Mutate(() =>
            {
                var x = _items.FirstOrDefault(i => i.Id == value.Id);
                if (x == null) return false;
                x.Name = value.Name; x.Number = value.Number; x.Customer = value.Customer; x.Equipment = value.Equipment;
                x.Owner = value.Owner; x.Deadline = value.Deadline; x.Risk = value.Risk;
                x.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                SaveLocked(x.Id, new { x.Name, x.Number, x.Customer, x.Equipment, x.Owner, x.Deadline, x.Risk, x.UpdatedAt });
                return true;
            });
        }
        public void Update(string id, string name, string kind, string customer, string system, string notes)
        {
            Mutate(() =>
            {
                var x = _items.FirstOrDefault(i => i.Id == id);
                if (x == null) return false;
                if (!string.IsNullOrWhiteSpace(name)) x.Name = name.Trim();
                if (!string.IsNullOrWhiteSpace(kind)) x.Kind = kind.Trim();
                x.Customer = (customer ?? "").Trim();
                x.System = (system ?? "").Trim();
                x.Notes = (notes ?? "").Trim();
                x.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                SaveLocked(id, new { x.Name, x.Kind, x.Customer, x.System, x.Notes, x.UpdatedAt });
                return true;
            });
        }
        public void UpdateProjectDetails(string id, string number, string equipment, string owner, string start, string deadline, string risk)
        {
            Mutate(() =>
            {
                var x = _items.FirstOrDefault(i => i.Id == id); if (x == null) return false;
                x.Number = (number ?? "").Trim(); x.Equipment = (equipment ?? "").Trim(); x.Owner = (owner ?? "").Trim();
                x.Start = (start ?? "").Trim(); x.Deadline = (deadline ?? "").Trim();
                var normalizedRisk = (risk ?? "medium").Trim().ToLowerInvariant();
                if (normalizedRisk != "low" && normalizedRisk != "medium" && normalizedRisk != "high" && normalizedRisk != "critical") normalizedRisk = "medium";
                x.Risk = normalizedRisk; x.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                SaveLocked(id, new { x.Number, x.Equipment, x.Owner, x.Start, x.Deadline, x.Risk, x.UpdatedAt });
                return true;
            });
        }
        public void TogglePin(string id) { ChangeOrganization(id, null); }
        public void SetArchived(string id, bool archived) { ChangeOrganization(id, archived); }

        private void ChangeOrganization(string id, bool? archived)
        {
            Mutate(() =>
            {
                var item = _items.FirstOrDefault(x => x.Id == id);
                if (item == null) throw new InvalidOperationException("项目已不存在。");
                if (archived == item.Archived) return false;
                if (!archived.HasValue && item.Archived) throw new InvalidOperationException("请先在项目中心恢复已归档项目。");

                // Older profiles can derive the current project from pin order. Keep that binding stable.
                var current = FindCurrent();
                if (current != null && current.Id != _state.CurrentId) SaveCurrentLocked(current.Id);
                if (archived.HasValue)
                {
                    item.Archived = archived.Value;
                    item.Pinned = false;
                }
                else item.Pinned = !item.Pinned;
                SaveLocked(id, new { item.Pinned, item.Archived });
                return true;
            });
        }

        public void Touch(string id)
        {
            Mutate(() =>
            {
                var x = _items.FirstOrDefault(i => i.Id == id);
                if (x == null) return false;
                x.LastOpenedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                SaveLocked(id, new { x.LastOpenedAt });
                return true;
            });
        }

        private Dictionary<string, object> RowFor(string id)
        {
            return _rows.Single(row => row != null && row.Any(pair =>
                string.Equals(pair.Key, "Id", StringComparison.OrdinalIgnoreCase) && Convert.ToString(pair.Value) == id));
        }

        private void SaveLocked(string id, object changes)
        {
            var row = RowFor(id);
            foreach (var field in Json.FromJson<Dictionary<string, object>>(Json.ToJson(changes)))
            {
                var key = row.Keys.SingleOrDefault(k => string.Equals(k, field.Key, StringComparison.OrdinalIgnoreCase));
                row[key ?? field.Key] = field.Value;
            }
            Json.SaveAtomic(FilePath, _rows, true);
        }

        private void Raise() { var h = Changed; if (h != null) h(); }

        private static void Normalize(EngineerWorkspace item)
        {
            if (item.StageProgress == null) item.StageProgress = EngineerWorkspace.DefaultProgress();
            if (item.StageWeights == null) item.StageWeights = EngineerWorkspace.DefaultWeights();
            foreach (var kv in EngineerWorkspace.DefaultProgress()) if (!item.StageProgress.ContainsKey(kv.Key)) item.StageProgress[kv.Key] = kv.Value;
            foreach (var kv in EngineerWorkspace.DefaultWeights()) if (!item.StageWeights.ContainsKey(kv.Key)) item.StageWeights[kv.Key] = kv.Value;
            if (string.IsNullOrEmpty(item.Risk)) item.Risk = "medium";
        }

        public class CurrentProjectState { public string CurrentId = ""; public bool Unbound; }
    }
}
