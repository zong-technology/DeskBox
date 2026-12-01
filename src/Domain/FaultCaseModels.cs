using System.Collections.Generic;

namespace DeskBox.Domain
{
    public sealed class FaultCase
    {
        public string Id = "", ProjectId = "", Fingerprint = "", Equipment = "", Severity = "", Status = "",
            Description = "", Cause = "", Solution = "", Owner = "", ReviewStatus = "unreviewed", ReviewedBy = "", ReviewId = "";
        public long Version, OccurredAt, UpdatedAt, ReviewedAt, ReviewedVersion;

        public bool CanReview
        {
            get { return Status == "closed" && !string.IsNullOrWhiteSpace(Cause) && !string.IsNullOrWhiteSpace(Solution) && ReviewStatus != "reviewed"; }
        }
    }

    public sealed class FaultCasePage
    {
        public List<FaultCase> Items = new List<FaultCase>();
        public int Total, Offset;
        public bool Recovered;
    }

    public sealed class FaultCaseReference
    {
        public string Id = "", Title = "", Source = "", Sha256 = "", ParentId = "";
        public int Revision;
    }

    public sealed class FaultCaseDetails
    {
        public FaultCase Case;
        public List<FaultCaseReference> Instruments = new List<FaultCaseReference>();
        public List<FaultCaseReference> Evidence = new List<FaultCaseReference>();
        public List<string> Issues = new List<string>();
        public bool Recovered;
    }

    internal sealed class FaultCaseReview
    {
        public string Id = "", IncidentId = "", Fingerprint = "", ReviewedBy = "";
        public long Version, ReviewedAt;
    }
}
