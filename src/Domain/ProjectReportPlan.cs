using System;
using System.Collections.Generic;
using DeskBox.Engineering;

namespace DeskBox.Domain
{
    public sealed class ProjectReportPlan
    {
        public string ProjectId = "", AuthorizedRoot = "";
        public bool Weekly, Enabled;
        public int MinuteOfDay = 8 * 60;
        public long Revision, AuthorizedAfter;
        public List<ProjectReportRun> History = new List<ProjectReportRun>();
        public bool Recovered { get; internal set; }

        public bool CanRunIn(ProjectContext project)
        {
            return !Recovered && Enabled && project != null && ProjectId == project.Id &&
                string.Equals(AuthorizedRoot, project.Root, StringComparison.Ordinal);
        }
    }

    public sealed class ProjectReportRun
    {
        public string Id = "", SlotDate = "", ReportDate = "", State = "running", FileName = "", Detail = "";
        public long StartedAt, FinishedAt;
    }
}
