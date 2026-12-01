using System;
using System.Collections.Generic;
using DeskBox.Engineering;

namespace DeskBox.Domain
{
    public sealed class ProjectWorkReportDraft
    {
        internal ProjectContext Scope { get; private set; }
        public string ProjectId { get { return Scope.Id; } }
        public bool Weekly { get; private set; }
        public DateTime FromDate { get; private set; }
        public DateTime ThroughDate { get; private set; }
        public DateTimeOffset GeneratedAt { get; private set; }
        public string TimeZoneId { get; private set; }
        public bool ValidationRecovered { get; private set; }
        public IReadOnlyList<string> Paragraphs { get; private set; }
        public string Preview { get { return string.Join(Environment.NewLine, Paragraphs); } }

        internal ProjectWorkReportDraft(ProjectContext scope, bool weekly, DateTime from, DateTime through,
            DateTimeOffset generatedAt, string timeZoneId, bool validationRecovered, List<string> paragraphs)
        {
            Scope = scope;
            Weekly = weekly;
            FromDate = from;
            ThroughDate = through;
            GeneratedAt = generatedAt;
            TimeZoneId = timeZoneId;
            ValidationRecovered = validationRecovered;
            Paragraphs = paragraphs.AsReadOnly();
        }
    }
}
