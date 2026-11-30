using System.Collections.Generic;

namespace DeskBox.Domain
{
    public sealed class CommunicationRevision
    {
        public string Id = "", ProjectId = "", Actor = "";
        public long ImportedAt;
        public EngineeringDocument Document;
    }

    public sealed class CommunicationCatalog
    {
        public string ProjectId = "", Stamp = "";
        public List<CommunicationRevision> Revisions = new List<CommunicationRevision>();
        public bool Recovered { get; internal set; }
    }

    public sealed class CommunicationPreview
    {
        public string ProjectId { get; internal set; }
        public EngineeringDocument Document { get; internal set; }
        internal string InputPath, Stamp, Hash;
    }
}
