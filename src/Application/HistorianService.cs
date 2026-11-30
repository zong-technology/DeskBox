using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Integration;

namespace DeskBox.AppServices
{
    public static class HistorianService
    {
        private const long DataLimit = 512L * 1024 * 1024;
        private const int PreviewRows = 24, DiagnosticLimit = 600, SeriesLimit = 128, TimestampLimit = 250000;

        public static HistorianPreview Preview(ProjectContext project, string path, HistorianFileFormat format, CancellationToken token)
        {
            string type = Path.GetExtension(path ?? "").ToLowerInvariant();
            if (type != ".csv" && type != ".tsv" && type != ".dat")
                throw new ArgumentException("请选择 CSV、TSV 或 DAT 分隔文本。");
            if (format == null || !",\t;|".Contains(format.Separator)) throw new ArgumentException("请选择有效的字段分隔符。");
            var settings = new HistorianFileFormat { Separator = format.Separator, HasHeader = format.HasHeader, Encoding = format.Encoding };
            EngineeringSource source;
            var rows = new List<HistorianRawRow>();
            string[] columns;
            using (var stream = EngineeringFiles.Open(project, path, type.Substring(1), "", DataLimit, token, out source))
            using (var reader = EngineeringFiles.Text(stream, settings.Encoding, source))
            {
                int line = 1, characters = 0, physicalLine;
                string[] first = FirstRecord(reader, settings.Separator, ref line, ref characters, token, out physicalLine);
                columns = Headers(first, settings.HasHeader);
                if (!settings.HasHeader && first != null) rows.Add(PreviewRecord(physicalLine, first));
                while (rows.Count < PreviewRows && HasText(reader, line))
                {
                    token.ThrowIfCancellationRequested();
                    physicalLine = line;
                    string[] cells = ReadRow(reader, settings.Separator, ref line, ref characters, token);
                    rows.Add(PreviewRecord(physicalLine, cells));
                }
            }
            return new HistorianPreview { ProjectId = project.Id, Path = Path.GetFullPath(path), Source = source, Format = settings,
                SourceHash = source.Sha256, Columns = columns, ColumnCount = columns.Length, Rows = rows };
        }

        public static HistorianReport Analyze(ProjectContext project, HistorianPreview preview, HistorianMapping mapping, CancellationToken token)
        {
            if (project == null || preview == null || project.Id != preview.ProjectId)
                throw new UnauthorizedAccessException("预览超出当前工程范围。");
            token.ThrowIfCancellationRequested();
            var options = CheckMapping(mapping, preview.ColumnCount);
            var times = new HistorianTimestamps(options.TimestampFormat, options.SourceTimeZoneId);
            var range = new HistorianTimestamps("", options.SourceTimeZoneId);
            long from = Boundary(range, options.From, DateTime.MinValue.Ticks);
            long to = Boundary(range, options.To, DateTime.MaxValue.Ticks);
            if (from > to) throw new ArgumentException("开始时间应早于或等于结束时间。");
            EngineeringSource source;
            using (var stream = EngineeringFiles.Open(project, preview.Path, preview.Source.Type, "", DataLimit, token, out source))
            {
                if (source.Sha256 != preview.SourceHash) throw new IOException("来源已经变化，请重新预览并核对映射。");
                using (var reader = EngineeringFiles.Text(stream, preview.Format.Encoding, source))
                {
                    var report = new HistorianReport { ProjectId = project.Id, Source = source, Mapping = options,
                        InputFormat = new HistorianFileFormat { Separator = preview.Format.Separator, HasHeader = preview.Format.HasHeader,
                            Encoding = preview.Format.Encoding } };
                    return Scan(reader, report, times, from, to, token);
                }
            }
        }

        private static HistorianReport Scan(TextReader reader, HistorianReport report, HistorianTimestamps times, long from, long to, CancellationToken token)
        {
            var options = report.Mapping;
            var separator = report.InputFormat.Separator;
            int line = 1, characters = 0, rowLine;
            string[] row = FirstRecord(reader, separator, ref line, ref characters, token, out rowLine);
            report.Columns = Headers(row, report.InputFormat.HasHeader);
            if (report.InputFormat.HasHeader && row != null)
            {
                rowLine = line;
                row = HasText(reader, line) ? ReadRow(reader, separator, ref line, ref characters, token) : null;
            }
            if (options.SeriesColumn < 0 && options.ValueColumns.Select(col => report.Columns[col]).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                != options.ValueColumns.Length)
                throw new ArgumentException("宽表数值列的名称重复。请改用唯一的列名。");
            var series = new Dictionary<string, HistorianAccumulator>(StringComparer.OrdinalIgnoreCase);
            var trends = new HistorianTrendBuckets();
            int indexedTimestamps = 0;
            long minimum = long.MaxValue, maximum = long.MinValue;
            while (row != null)
            {
                token.ThrowIfCancellationRequested();
                report.Rows++;
                if (Blank(row)) report.BlankRows++;
                else if (row.Length != report.Columns.Length)
                {
                    report.MalformedRows++;
                    Problem(report, "column-count", rowLine, "", row.Length + " / " + report.Columns.Length);
                }
                else
                {
                    long utc;
                    string timeError = times.Read(row[options.TimeColumn], out utc);
                    if (timeError != null)
                    {
                        report.UnusableTimeRows++;
                        Problem(report, timeError, rowLine, "", row[options.TimeColumn]);
                    }
                    else if (utc < from || utc > to) report.OutsideTimeRange++;
                    else
                    {
                        report.MatchedRows++;
                        minimum = Math.Min(minimum, utc);
                        maximum = Math.Max(maximum, utc);
                        string label = options.SeriesColumn < 0 ? null : row[options.SeriesColumn].Trim();
                        string quality = options.QualityColumn < 0 ? null : row[options.QualityColumn].Trim();
                        foreach (int column in options.ValueColumns)
                        {
                            var name = label ?? report.Columns[column];
                            if (name.Length == 0 || name.Length > 256)
                            {
                                Problem(report, "invalid-series", rowLine, "", name);
                                continue;
                            }
                            if (name.IndexOf(options.SeriesContains, StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                report.ExcludedSeriesSamples++;
                                continue;
                            }
                            HistorianAccumulator item;
                            if (!series.TryGetValue(name, out item))
                            {
                                if (series.Count == SeriesLimit)
                                    throw new InvalidDataException("当前范围超过 128 个变量。请缩小时间范围或按位号筛选后重新分析。");
                                item = new HistorianAccumulator(name);
                                series.Add(name, item);
                            }
                            if (report.DuplicateScanComplete)
                            {
                                int first;
                                if (item.Timestamps.TryGetValue(utc, out first))
                                {
                                    item.Summary.SuspectedDuplicates++;
                                    Problem(report, "duplicate-time", rowLine, item.Summary.Name, "首次记录 L" + first);
                                }
                                else if (indexedTimestamps == TimestampLimit) report.DuplicateScanComplete = false;
                                else { item.Timestamps.Add(utc, rowLine); indexedTimestamps++; }
                                if (report.DuplicateScanComplete) report.DuplicateCheckedSamples++;
                            }
                            var value = Sample(report, item.Summary, row[column], quality, rowLine);
                            if (value.HasValue) trends.Add(series.Values, item, utc, value.Value, rowLine);
                        }
                    }
                }
                rowLine = line;
                row = HasText(reader, line) ? ReadRow(reader, separator, ref line, ref characters, token) : null;
            }
            if (report.MatchedRows > 0)
            {
                report.FirstUtc = HistorianTimestamps.Iso(minimum);
                report.LastUtc = HistorianTimestamps.Iso(maximum);
            }
            report.GapScanComplete = report.DuplicateScanComplete && options.ExpectedIntervalSeconds > 0;
            report.TrendBucketSeconds = trends.Seconds;
            foreach (var item in series.Values.OrderBy(value => value.Summary.Name, StringComparer.OrdinalIgnoreCase))
            {
                token.ThrowIfCancellationRequested();
                if (report.GapScanComplete) CountGaps(report, item, token);
                item.FinishTrend();
                report.Series.Add(item.Summary);
            }
            return report;
        }

        private static double? Sample(HistorianReport report, HistorianSeries series, string input, string quality, int line)
        {
            series.Samples++;
            bool trendQuality = quality == null || quality.Equals("Good", StringComparison.OrdinalIgnoreCase);
            if (quality != null)
            {
                if (trendQuality) series.Good++;
                else if (quality.Equals("Bad", StringComparison.OrdinalIgnoreCase))
                { series.Bad++; Problem(report, "bad-quality", line, series.Name, quality); }
                else if (quality.Equals("Uncertain", StringComparison.OrdinalIgnoreCase))
                { series.Uncertain++; Problem(report, "uncertain-quality", line, series.Name, quality); }
                else { series.UnknownQuality++; Problem(report, "unknown-quality", line, series.Name, quality); }
            }
            var value = input.Trim();
            if (value.Length == 0)
            {
                series.MissingValues++;
                Problem(report, "missing-value", line, series.Name, "");
                return null;
            }
            double number;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) || double.IsNaN(number) || double.IsInfinity(number))
            {
                series.TextValues++;
                Problem(report, "non-numeric", line, series.Name, value);
                return null;
            }
            series.NumericValues++;
            if (!trendQuality) return null;
            series.TrendEligible++;
            series.TrendMin = series.TrendMin.HasValue ? Math.Min(series.TrendMin.Value, number) : number;
            series.TrendMax = series.TrendMax.HasValue ? Math.Max(series.TrendMax.Value, number) : number;
            return number;
        }

        private static void CountGaps(HistorianReport report, HistorianAccumulator item, CancellationToken token)
        {
            long threshold = report.Mapping.ExpectedIntervalSeconds * TimeSpan.TicksPerSecond;
            long prior = -1;
            foreach (var entry in item.Timestamps.OrderBy(pair => pair.Key))
            {
                token.ThrowIfCancellationRequested();
                if (prior >= 0 && entry.Key - prior > threshold)
                {
                    item.Summary.GapCount++;
                    Problem(report, "gap", entry.Value, item.Summary.Name, HistorianTimestamps.Iso(prior) + " → " +
                        HistorianTimestamps.Iso(entry.Key) + " · " + TimeSpan.FromTicks(entry.Key - prior).TotalSeconds.ToString("G", CultureInfo.InvariantCulture) + " s");
                }
                prior = entry.Key;
            }
        }

        private static HistorianMapping CheckMapping(HistorianMapping draft, int columns)
        {
            if (draft == null || draft.ValueColumns == null || draft.ValueColumns.Length < 1 || draft.ValueColumns.Length > 6 ||
                draft.TimeColumn < 0 || draft.SeriesColumn < -1 || draft.QualityColumn < -1 ||
                (draft.SeriesColumn >= 0 && draft.ValueColumns.Length != 1))
                throw new ArgumentException("请选择时间戳和 1–6 个值列。包含位号列的长表请选择一个值列。");
            var copy = new HistorianMapping { TimeColumn = draft.TimeColumn, SeriesColumn = draft.SeriesColumn,
                QualityColumn = draft.QualityColumn, ValueColumns = (int[])draft.ValueColumns.Clone(),
                TimestampFormat = (draft.TimestampFormat ?? "").Trim(), SourceTimeZoneId = (draft.SourceTimeZoneId ?? "").Trim(),
                From = (draft.From ?? "").Trim(), To = (draft.To ?? "").Trim(), SeriesContains = (draft.SeriesContains ?? "").Trim(),
                ExpectedIntervalSeconds = draft.ExpectedIntervalSeconds };
            var indexes = copy.ValueColumns.Concat(new[] { copy.TimeColumn, copy.SeriesColumn, copy.QualityColumn }.Where(index => index >= 0)).ToArray();
            if (indexes.Any(index => index < 0 || index >= columns) || indexes.Distinct().Count() != indexes.Length)
                throw new ArgumentException("时间戳、位号、质量和值列必须指向不同的有效列。");
            if (copy.ExpectedIntervalSeconds < 0 || copy.ExpectedIntervalSeconds > 31 * 24 * 3600 || copy.SeriesContains.Length > 256)
                throw new ArgumentException("间隔应为 0 至 31 天的整数秒，位号筛选不超过 256 字符。");
            return copy;
        }

        private static long Boundary(HistorianTimestamps parser, string text, long fallback)
        {
            if (text.Length == 0) return fallback;
            long time;
            if (parser.Read(text, out time) != null)
                throw new ArgumentException("筛选时间使用带偏移的 ISO 时间，或使用无偏移 ISO 时间并指定源时区。");
            return time;
        }

        private static string[] FirstRecord(TextReader reader, char separator, ref int line, ref int characters, CancellationToken token, out int physical)
        {
            physical = line;
            while (HasText(reader, line))
            {
                token.ThrowIfCancellationRequested();
                physical = line;
                var row = ReadRow(reader, separator, ref line, ref characters, token);
                if (!Blank(row)) return row;
            }
            return null;
        }

        private static string[] Headers(string[] first, bool hasHeader)
        {
            if (first == null) return new string[0];
            if (hasHeader && first.Any(cell => cell.Trim().Length > 256)) throw new InvalidDataException("表头列名不得超过 256 字符。");
            return first.Select((cell, index) =>
                hasHeader && !string.IsNullOrWhiteSpace(cell) ? cell.Trim() : "列 " + (index + 1).ToString(CultureInfo.InvariantCulture)).ToArray();
        }

        private static HistorianRawRow PreviewRecord(int line, string[] cells)
        {
            return new HistorianRawRow { Line = line, Cells = cells.Select(cell => Short(cell, 240)).ToArray() };
        }

        private static bool Blank(string[] row) { return row.Length == 1 && string.IsNullOrWhiteSpace(row[0]); }

        private static bool HasText(TextReader text, int line)
        {
            try { return text.Peek() >= 0; }
            catch (DecoderFallbackException error) { throw DecodingError(line, error); }
        }

        private static string[] ReadRow(TextReader text, char separator, ref int line, ref int characters, CancellationToken token)
        {
            try { return EngineeringTables.ReadDelimitedRow(text, separator, ref line, ref characters, token, int.MaxValue, true); }
            catch (DecoderFallbackException error) { throw DecodingError(line, error); }
        }

        private static InvalidDataException DecodingError(int line, DecoderFallbackException error)
        {
            return new InvalidDataException("历史资料无法按选定编码解码，位置接近 L" + line + "。", error);
        }

        private static void Problem(HistorianReport report, string code, int line, string series, string detail)
        {
            long count;
            report.ProblemCounts.TryGetValue(code, out count);
            report.ProblemCounts[code] = count + 1;
            if (report.Problems.Count < DiagnosticLimit)
                report.Problems.Add(new HistorianProblem { Code = code, Line = line, Series = series, Detail = Short(detail, 160) });
        }

        internal static string Short(string value, int count)
        {
            return value.Length <= count ? value : value.Substring(0, count) + "…";
        }

        public static string Locate(ProjectContext project, string sourceProjectId, EngineeringSource source, int line, CancellationToken token)
        {
            RequireScope(project, sourceProjectId);
            return EngineeringDocuments.Excerpt(project, source, line, 10, token, DataLimit);
        }

        public static UflInspection InspectConfiguration(ProjectContext project, string path, string encoding, CancellationToken token)
        {
            string extension = Path.GetExtension(path ?? "").ToLowerInvariant();
            if (extension != ".ini" && extension != ".ufl") throw new ArgumentException("请选择 UFL 配置 .ini 或 .ufl。");
            EngineeringSource source;
            using (var stream = EngineeringFiles.Open(project, path, "ufl", "", 2 * 1024 * 1024, token, out source))
            using (var reader = EngineeringFiles.Text(stream, encoding, source))
            {
                var result = new UflInspection { ProjectId = project.Id, Document = new EngineeringDocument { Source = source } };
                try { UflConfiguration.Read(reader, result, token); }
                catch (DecoderFallbackException error) { throw new InvalidDataException("UFL 配置无法按选定编码解码。", error); }
                return result;
            }
        }

        public static void Export(ProjectContext project, HistorianReport report, string path, CancellationToken token)
        {
            if (report == null) throw new ArgumentNullException("report");
            ExportJson(project, report.ProjectId, report, path, token);
        }

        public static void Export(ProjectContext project, UflInspection report, string path, CancellationToken token)
        {
            if (report == null) throw new ArgumentNullException("report");
            ExportJson(project, report.ProjectId, report, path, token);
        }

        private static void ExportJson(ProjectContext project, string id, object report, string path, CancellationToken token)
        {
            RequireScope(project, id);
            if (!".json".Equals(Path.GetExtension(path), StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("请使用 .json 报告文件名。");
            EngineeringFiles.Export(project, path, stream =>
            {
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 32768, true))
                    writer.Write(Json.ToJson(report));
            }, token);
        }

        private static void RequireScope(ProjectContext project, string id)
        {
            if (project == null || project.Id != id) throw new UnauthorizedAccessException("结果超出当前工程范围。");
        }
    }
}
