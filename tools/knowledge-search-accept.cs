using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DeskBox;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Engineering;

public static class KnowledgeSearchAccept
{
    private static int pass, fail;
    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) pass++; else fail++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail.Length == 0 ? "" : " · " + detail));
    }

    public static int Main()
    {
        string sandbox = Path.Combine(Path.GetTempPath(), "deskbox-knowledge-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(sandbox, "Project-A");
        string nested = Path.Combine(root, "Project-B");
        string outside = Path.Combine(sandbox, "Outside");
        string data = Path.Combine(sandbox, "appdata");
        Directory.CreateDirectory(root); Directory.CreateDirectory(nested); Directory.CreateDirectory(outside); Directory.CreateDirectory(data);
        Store.DataDir = data; AppPaths.DataDir = data;
        Environment.SetEnvironmentVariable("DESKBOX_DOCUMENT_PYTHON", FindPython());
        File.WriteAllText(Path.Combine(root, "01-single.txt"), "[仪表说明]\n温度传感器检查。", new UTF8Encoding(false));
        string rankedPath = Path.Combine(root, "02-ranked.md");
        File.WriteAllText(rankedPath, "# 测试记录\n温度联锁校验：超限时触发报警。", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(nested, "private.txt"), "NestedProjectSecretMarker", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(outside, "outside.txt"), "OutsideProjectSecretMarker", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(root, "broken.docx"), "not a zip document", new UTF8Encoding(false));

        try
        {
            var projects = new WorkspaceStore();
            var parent = projects.Add("工程 A", root, "CSV");
            projects.Add("工程 B", nested, "CSV");
            projects.SetCurrent(parent.Id);
            var context = projects.Context;
            var result = KnowledgeSearchService.Search(context, root, "温度 联锁", 20, System.Threading.CancellationToken.None);
            Check("本地多词搜索返回结果", result.Ok && result.Hits.Count > 0, result.Error);
            Check("多个匹配词的资料排在单词命中之前", result.Hits.Count > 1 && result.Hits[0].Path == rankedPath && result.Hits[0].MatchedTerms.Count == 2);
            Check("结果保留原文行定位", result.Hits.Any(hit => hit.Path == rankedPath && hit.Source.Contains("行 2") && hit.Excerpt.Contains("超限时")));
            string expectedHash;
            using (var sha = SHA256.Create()) expectedHash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(rankedPath))).Replace("-", "").ToLowerInvariant();
            Check("结果哈希对应检索到的文件字节", result.Hits.Any(hit => hit.Path == rankedPath && hit.Sha256 == expectedHash));
            Check("结果路径以当前工程相对路径展示", result.Hits.Any(hit => hit.DisplayPath == "02-ranked.md"));
            Check("损坏的 Office 文件报告读取错误", result.Issues.Any(issue => issue.Path == "broken.docx"));

            var isolated = KnowledgeSearchService.Search(context, root, "NestedProjectSecretMarker", 20, System.Threading.CancellationToken.None);
            Check("嵌套项目内容不会串入父项目搜索", isolated.Ok && isolated.Hits.Count == 0);
            var rejected = KnowledgeSearchService.Search(context, outside, "OutsideProjectSecretMarker", 20, System.Threading.CancellationToken.None);
            Check("越界目录在启动解析器前拒绝", !rejected.Ok && rejected.Error.Contains("授权范围"));
            using (var cancellation = new System.Threading.CancellationTokenSource())
            {
                cancellation.Cancel();
                var stopped = KnowledgeSearchService.Search(context, root, "温度", 20, cancellation.Token);
                Check("预先取消不启动文档扫描", !stopped.Ok && stopped.Error.Contains("取消"));
            }
            projects.SetCurrent(projects.Items.First(item => item.Root == nested).Id);
            var switched = KnowledgeSearchService.Search(projects.Context, nested, "NestedProjectSecretMarker", 20, System.Threading.CancellationToken.None);
            Check("切换工程后可检索新工程资料", switched.Ok && switched.ProjectId != result.ProjectId && switched.Hits.Count == 1);
        }
        catch (Exception ex) { Check("验收未出现未处理异常", false, ex.ToString()); }
        finally { try { Directory.Delete(sandbox, true); } catch { } }
        Console.WriteLine("Knowledge search acceptance: PASS " + pass + " / FAIL " + fail);
        return fail == 0 ? 0 : 1;
    }

    private static string FindPython()
    {
        string env = Environment.GetEnvironmentVariable("DESKBOX_DOCUMENT_PYTHON");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        if (File.Exists("/usr/bin/python3")) return "/usr/bin/python3";
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var directory in path.Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(directory)) continue;
            string candidate = Path.Combine(directory, Environment.OSVersion.Platform == PlatformID.Win32NT ? "python.exe" : "python3");
            if (File.Exists(candidate)) return candidate;
        }
        return "python.exe";
    }
}
