using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using DeskBox.Domain;
using DeskBox.Engineering;

namespace DeskBox.AppServices
{
    public sealed partial class ValidationService
    {
        internal ScreenEvidenceReceipt SaveScreenshot(ProjectContext project, ScreenEvidenceFrame frame, Stream original, Stream derivative,
            string executionId, string incidentId, string description, Func<long> incidentVersion, CancellationToken token)
        {
            var projectId = Scope(project);
            var stem = "DeskBox-" + frame.CapturedAt.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var originalName = stem + "-original.png";
            var derivativeName = stem + "-annotated.png";
            var originalSource = ScreenshotSource(frame, originalName, original, token);
            var derivativeSource = derivative == null ? null : ScreenshotSource(frame, derivativeName, derivative, token);
            var note = Clean(description, 1500);
            return ArchiveTransaction(projectId, token, (snapshot, directory, added) =>
            {
                var execution = Ref<TestExecution>(snapshot, executionId);
                if (execution != null && execution.Status == "withdrawn")
                    throw new InvalidOperationException("测试执行已撤回，请重新选择关联记录。");
                var proof = StageEvidence(snapshot, directory, added, ScreenshotDraft(execution, note, null),
                    original, originalName, original.Length, originalSource, token);
                var edited = derivative == null ? null : StageEvidence(snapshot, directory, added, ScreenshotDraft(execution, note, proof),
                    derivative, derivativeName, derivative.Length, derivativeSource, token);
                var version = incidentVersion();
                if (version > 0)
                {
                    LinkScreenshotIncident(snapshot, proof, incidentId, version);
                    if (edited != null) LinkScreenshotIncident(snapshot, edited, incidentId, version);
                }
                return new ScreenEvidenceReceipt { Original = proof, Derivative = edited };
            });
        }

        private static Evidence ScreenshotDraft(TestExecution execution, string description, Evidence parent)
        {
            return new Evidence
            {
                Title = parent == null ? "工程截图原图" : "工程截图标注副本",
                Description = description,
                ExecutionId = execution == null ? "" : execution.Id,
                TestCaseId = execution == null ? "" : execution.TestCaseId,
                Stage = execution == null ? "" : execution.Stage,
                ParentEvidenceId = parent == null ? "" : parent.Id
            };
        }

        private static ValidationSource ScreenshotSource(ScreenEvidenceFrame frame, string name, Stream png, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(png)).Replace("-", "").ToLowerInvariant();
            png.Position = 0;
            token.ThrowIfCancellationRequested();
            return new ValidationSource { Type = "screenshot", Document = name, Version = Clean(frame.Project.Version, 240),
                Location = string.Format(CultureInfo.InvariantCulture, "{0} · UTC {1:O} · {2},{3} · {4}×{5} px",
                    frame.Mode, frame.CapturedAt, frame.Bounds.X, frame.Bounds.Y, frame.Bounds.Width, frame.Bounds.Height),
                Sha256 = hash };
        }

        private static void LinkScreenshotIncident(ValidationSnapshot snapshot, Evidence proof, string incidentId, long version)
        {
            Put(snapshot, new TraceLink { FromId = proof.Id, ToId = incidentId, Kind = "incident", TargetProjectId = snapshot.ProjectId,
                Stage = proof.Stage, Status = "active", Source = new ValidationSource { Type = "incident",
                    Version = version.ToString(CultureInfo.InvariantCulture) } }, 0);
        }
    }
}
