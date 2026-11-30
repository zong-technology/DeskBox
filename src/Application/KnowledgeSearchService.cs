using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        public List<string> Terms = new List<string>();
        public List<KnowledgeSearchHit> Hits = new List<KnowledgeSearchHit>();
        public List<KnowledgeSearchIssue> Issues = new List<KnowledgeSearchIssue>();
    }

    /// <summary>Bounded, local document search. Agent callers return tool output under AgentRuntime's project egress policy.</summary>
    public static class KnowledgeSearchService
    {
        public static KnowledgeSearchOutcome Search(ProjectContext project, string root, string query, int limit, CancellationToken cancellation)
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

            var request = new Dictionary<string, string>
            {
                { "op", "search" }, { "root", fullRoot }, { "keyword", outcome.Query },
                { "limit", Math.Max(1, Math.Min(30, limit)).ToString(System.Globalization.CultureInfo.InvariantCulture) },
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
            outcome.Terms = payload.Terms ?? new List<string>();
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

        public sealed class KnowledgeSearchPayload
        {
            public List<KnowledgeSearchHitPayload> Hits = new List<KnowledgeSearchHitPayload>();
            public int Scanned;
            public bool Incomplete;
            public List<string> Terms = new List<string>();
            public List<KnowledgeSearchIssuePayload> Errors = new List<KnowledgeSearchIssuePayload>();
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
