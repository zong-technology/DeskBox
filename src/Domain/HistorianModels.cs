using System.Collections.Generic;

namespace DeskBox.Domain
{
    public sealed class HistorianFileFormat
    {
        public char Separator = ',';
        public bool HasHeader = true;
        public string Encoding = "auto";
    }

    public sealed class HistorianMapping
    {
        public int TimeColumn = -1, SeriesColumn = -1, QualityColumn = -1;
        public int[] ValueColumns = new int[0];
        public string TimestampFormat = "", SourceTimeZoneId = "", From = "", To = "", SeriesContains = "";
        public int ExpectedIntervalSeconds;
    }

    public sealed class HistorianRawRow
    {
        public int Line;
        public string[] Cells;
    }

    public sealed class HistorianPreview
    {
        public string ProjectId { get; internal set; }
        public EngineeringSource Source { get; internal set; }
        public string[] Columns { get; internal set; }
        public List<HistorianRawRow> Rows { get; internal set; }
        internal string Path, SourceHash;
        internal HistorianFileFormat Format;
        internal int ColumnCount;
    }

    public sealed class HistorianProblem
    {
        public string Code = "", Series = "", Detail = "";
        public int Line;
    }

    public sealed class HistorianPoint
    {
        public string Utc = "";
        public double Value;
        public int Line;
    }

    public sealed class HistorianSeries
    {
        public string Name = "";
        public long Samples, MissingValues, TextValues, NumericValues, Good, Bad, Uncertain, UnknownQuality;
        public long SuspectedDuplicates, GapCount, TrendEligible;
        public double? TrendMin, TrendMax;
        public List<HistorianPoint> Trend = new List<HistorianPoint>();
    }

    public sealed class HistorianReport
    {
        public int Version = 1;
        public string ProjectId = "", FirstUtc = "", LastUtc = "";
        public EngineeringSource Source;
        public HistorianFileFormat InputFormat;
        public HistorianMapping Mapping;
        public string[] Columns;
        public long Rows, BlankRows, MalformedRows, UnusableTimeRows, OutsideTimeRange, MatchedRows, ExcludedSeriesSamples;
        public bool DuplicateScanComplete = true;
        public long DuplicateCheckedSamples;
        public bool GapScanComplete;
        public double TrendBucketSeconds;
        public Dictionary<string, long> ProblemCounts = new Dictionary<string, long>();
        public List<HistorianProblem> Problems = new List<HistorianProblem>();
        public List<HistorianSeries> Series = new List<HistorianSeries>();
    }

    public sealed class UflInspection
    {
        public int Version = 1;
        public string ProjectId = "";
        public EngineeringDocument Document;
        public int OtherSourceLines;
    }
}
