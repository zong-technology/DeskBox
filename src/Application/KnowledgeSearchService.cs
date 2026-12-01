using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using DeskBox.Ai;
using DeskBox.Core;
using DeskBox.Engineering;

namespace DeskBox.AppServices
{
    public sealed class KnowledgeSearchHit
    {
        public string Path = "";
        public string DisplayPath = "";
        public string Source = "";
        public string Excerpt = "";
        public string Sha256 = "";
        public int Score;
        public List<string> MatchedTerms = new List<string>();
    }

    public sealed class KnowledgeSearchIssue
    {
        public string Path = "";
        public string Error = "";
    }

    public sealed class KnowledgeSearchOutcome
    {
        public bool Ok;
        public string ProjectId = "";
        public string Query = "";
        public string Error = "";
        public int Scanned;
        public bool Incomplete;
        public bool HitsTruncated;
        public string NextCursor = "";
        public List<string> Terms = new List<string>();
        public List<KnowledgeSearchHit> Hits = new List<KnowledgeSearchHit>();
        public List<KnowledgeSearchIssue> Issues = new List<KnowledgeSearchIssue>();
    }

    /// <summary>Bounded, local document search. Agent callers return tool output under AgentRuntime's project egress policy.</summary>
    public static class KnowledgeSearchService
    {
        public static KnowledgeSearchOutcome Search(ProjectContext project, string root, string query, int limit, CancellationToken cancellation)
        {
            return Search(project, root, query, limit, "", cancellation);
        }

        public static KnowledgeSearchOutcome Search(ProjectContext project, string root, string query, int limit, string cursor, CancellationToken cancellation)
        {
            var outcome = new KnowledgeSearchOutcome { ProjectId = project == null ? "" : project.Id, Query = (query ?? "").Trim() };
            if (project == null) { outcome.Error = "请先选择当前工程；知识检索仅在工程目录内运行。"; return outcome; }
            if (outcome.Query.Length == 0 || outcome.Query.Length > 256)
            { outcome.Error = "请输入 1 至 256 个字符的搜索词。"; return outcome; }
            if (cancellation.IsCancellationRequested) { outcome.Error = "搜索已取消。"; return outcome; }

            string fullRoot;
            try { fullRoot = Path.GetFullPath(string.IsNullOrWhiteSpace(root) ? project.Root : root); }
            catch (Exception ex) { outcome.Error = "搜索目录无效：" + ex.Message; return outcome; }
            if (!project.CanAccessPath(fullRoot))
            { outcome.Error = "搜索目录不在当前工程的授权范围内，或包含重解析路径。"; return outcome; }
            string safeCursor;
            if (!TryUnwrapCursor(project, fullRoot, outcome.Query, cursor, out safeCursor))
            { outcome.Error = "续页位置不属于当前工程范围，请重新开始搜索。"; return outcome; }

            var request = new Dictionary<string, string>
            {
                { "op", "search" }, { "root", fullRoot }, { "keyword", outcome.Query },
                { "limit", Math.Max(1, Math.Min(300, limit)).ToString(System.Globalization.CultureInfo.InvariantCulture) },
                { "cursor", safeCursor },
                { "excluded_roots", Json.ToJson(project.NestedRoots) }
            };
            var response = DocumentSkills.Run(request, cancellation);
            if (!response.Ok)
            {
                outcome.Error = cancellation.IsCancellationRequested ? "搜索已取消。" : response.Error;
                return outcome;
            }
            if (cancellation.IsCancellationRequested) { outcome.Error = "搜索已取消。"; return outcome; }

            var payload = Json.FromJson<KnowledgeSearchPayload>(response.Text);
            if (payload == null || payload.Hits == null)
            { outcome.Error = "文档解析服务返回了无法读取的搜索结果。"; return outcome; }
            outcome.Ok = true;
            outcome.Scanned = Math.Max(0, payload.Scanned);
            outcome.Incomplete = payload.Incomplete;
            outcome.HitsTruncated = payload.HitsTruncated;
            outcome.Terms = payload.Terms ?? new List<string>();
            if (payload.Incomplete && !payload.HitsTruncated && string.IsNullOrWhiteSpace(payload.NextCursor))
            { outcome.Ok = false; outcome.Error = "搜索批次不完整，但解析服务没有提供安全的续页位置。"; return outcome; }
            string workerCursor;
            if (!TryNormalizeCursor(project, fullRoot, payload.NextCursor, out workerCursor))
            { outcome.Ok = false; outcome.Error = "文档解析服务返回了无效的续页位置。"; return outcome; }
            if (payload.Incomplete && !payload.HitsTruncated && !string.IsNullOrEmpty(workerCursor)
                && string.Equals(safeCursor, workerCursor, StringComparison.OrdinalIgnoreCase))
            { outcome.Ok = false; outcome.Error = "搜索续页位置没有前进；为避免重复扫描，已停止本批。"; return outcome; }
            outcome.NextCursor = string.IsNullOrEmpty(workerCursor) ? "" : CreateCursor(project, fullRoot, outcome.Query, workerCursor);
            string prefix = fullRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (var item in payload.Hits)
            {
                if (cancellation.IsCancellationRequested) { outcome.Hits.Clear(); outcome.Error = "搜索已取消。"; outcome.Ok = false; return outcome; }
                if (item == null || string.IsNullOrWhiteSpace(item.Path)) continue;
                string fullPath;
                try { fullPath = Path.GetFullPath(item.Path); }
                catch { continue; }
                if (!project.CanAccessPath(fullPath) || !ProjectContext.Under(fullPath, fullRoot)) continue;
                if (string.IsNullOrWhiteSpace(item.Source) || !IsSha256(item.Sha256))
                {
                    outcome.Issues.Add(new KnowledgeSearchIssue { Path = Path.GetFileName(fullPath), Error = "检索结果缺少有效的原文定位或 SHA-256，已忽略。" });
                    continue;
                }
                var relative = fullPath.Length > prefix.Length
                    ? fullPath.Substring(prefix.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    : Path.GetFileName(fullPath);
                outcome.Hits.Add(new KnowledgeSearchHit
                {
                    Path = fullPath,
                    DisplayPath = relative,
                    Source = item.Source ?? "",
                    Excerpt = item.Excerpt ?? "",
                    Sha256 = item.Sha256 ?? "",
                    Score = item.Score,
                    MatchedTerms = item.MatchedTerms ?? new List<string>()
                });
            }
            if (payload.Errors != null)
            {
                foreach (var issue in payload.Errors)
                {
                    if (issue == null) continue;
                    string fullPath;
                    try { fullPath = Path.GetFullPath(issue.Path ?? ""); }
                    catch { continue; }
                    if (!project.CanAccessPath(fullPath) || !ProjectContext.Under(fullPath, fullRoot)) continue;
                    outcome.Issues.Add(new KnowledgeSearchIssue
                    {
                        Path = fullPath.Length > prefix.Length ? fullPath.Substring(prefix.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : Path.GetFileName(fullPath),
                        Error = issue.Error ?? "文档读取失败。"
                    });
                }
            }
            return outcome;
        }

        private static bool IsSha256(string value)
        {
            return value != null && value.Length == 64 && value.All(Uri.IsHexDigit);
        }

        private static bool TryNormalizeCursor(ProjectContext project, string root, string cursor, out string normalized)
        {
            normalized = "";
            if (string.IsNullOrWhiteSpace(cursor)) return true;
            if (cursor.Length > 4096 || cursor.IndexOf('\0') >= 0 || Path.IsPathRooted(cursor)) return false;
            var parts = cursor.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts.Any(part => part == "." || part == "..")) return false;
            try
            {
                if (File.Exists(root)) return false;
                string candidate = Path.GetFullPath(Path.Combine(root, string.Join(Path.DirectorySeparatorChar.ToString(), parts)));
                if (Directory.Exists(candidate) || !ProjectContext.Under(candidate, root) || !project.CanAccessPath(candidate)) return false;
                normalized = string.Join("/", parts);
                return true;
            }
            catch { return false; }
        }

        private static bool TryUnwrapCursor(ProjectContext project, string root, string query, string cursor, out string relativePath)
        {
            relativePath = "";
            if (string.IsNullOrWhiteSpace(cursor)) return true;
            if (cursor.Length > 16384 || cursor.Any(character => !(character >= 'A' && character <= 'Z'
                || character >= 'a' && character <= 'z' || character >= '0' && character <= '9' || character == '-' || character == '_')))
                return false;
            string encoded = cursor.Replace('-', '+').Replace('_', '/');
            int padding = encoded.Length % 4;
            if (padding == 1) return false;
            if (padding != 0) encoded = encoded.PadRight(encoded.Length + (4 - padding), '=');
            try
            {
                var payload = Json.FromJson<KnowledgeSearchCursor>(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                if (payload == null || payload.Version != 1 || payload.ProjectId != project.Id
                    || !PathEquals(payload.Root, root) || payload.Query != query
                    || payload.NestedRoots != Json.ToJson(project.NestedRoots.OrderBy(path => path).ToArray())) return false;
                return TryNormalizeCursor(project, root, payload.Path, out relativePath);
            }
            catch { return false; }
        }

        private static string CreateCursor(ProjectContext project, string root, string query, string relativePath)
        {
            string json = Json.ToJson(new KnowledgeSearchCursor
            {
                Version = 1,
                ProjectId = project.Id,
                Root = root,
                Query = query,
                NestedRoots = Json.ToJson(project.NestedRoots.OrderBy(path => path).ToArray()),
                Path = relativePath
            });
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static bool PathEquals(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
            try
            {
                var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), comparison);
            }
            catch { return false; }
        }

        public sealed class KnowledgeSearchPayload
        {
            public List<KnowledgeSearchHitPayload> Hits = new List<KnowledgeSearchHitPayload>();
            public int Scanned;
            public bool Incomplete;
            public bool HitsTruncated;
            public string NextCursor = "";
            public List<string> Terms = new List<string>();
            public List<KnowledgeSearchIssuePayload> Errors = new List<KnowledgeSearchIssuePayload>();
        }
        private sealed class KnowledgeSearchCursor
        {
            public int Version = 1;
            public string ProjectId = "", Root = "", Query = "", NestedRoots = "", Path = "";
        }
        public sealed class KnowledgeSearchHitPayload
        {
            public string Path = "", Source = "", Excerpt = "", Sha256 = "";
            public int Score;
            public List<string> MatchedTerms = new List<string>();
        }
        public sealed class KnowledgeSearchIssuePayload { public string Path = "", Error = ""; }
    }
}
