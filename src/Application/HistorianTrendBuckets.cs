using System;
using System.Collections.Generic;
using System.Linq;
using DeskBox.Domain;

namespace DeskBox.AppServices
{
    internal sealed class HistorianAccumulator
    {
        internal readonly HistorianSeries Summary;
        internal readonly Dictionary<long, int> Timestamps = new Dictionary<long, int>();
        internal Dictionary<long, HistorianBucket> Buckets = new Dictionary<long, HistorianBucket>();

        internal HistorianAccumulator(string name) { Summary = new HistorianSeries { Name = name }; }

        internal void Add(long bucket, HistorianSample sample)
        {
            HistorianBucket value;
            if (!Buckets.TryGetValue(bucket, out value))
            {
                value = new HistorianBucket(sample);
                Buckets.Add(bucket, value);
            }
            else value.Add(sample);
        }

        internal void MergeBins(int shift)
        {
            var previous = Buckets;
            Buckets = new Dictionary<long, HistorianBucket>();
            foreach (var bucket in previous)
                foreach (var sample in bucket.Value.Samples()) Add(bucket.Key >> shift, sample);
        }

        internal void FinishTrend()
        {
            Summary.Trend = Buckets.Values.SelectMany(value => value.Samples()).Distinct().OrderBy(sample => sample.Utc).ThenBy(sample => sample.Line)
                .Select(sample => new HistorianPoint { Utc = HistorianTimestamps.Iso(sample.Utc), Line = sample.Line, Value = sample.Value }).ToList();
        }
    }

    internal struct HistorianSample
    {
        internal readonly long Utc;
        internal readonly int Line;
        internal readonly double Value;

        internal HistorianSample(long utc, int line, double value)
        {
            Utc = utc;
            Line = line;
            Value = value;
        }
    }

    internal sealed class HistorianBucket
    {
        private HistorianSample first, last, min, max;

        internal HistorianBucket(HistorianSample sample) { first = last = min = max = sample; }

        internal void Add(HistorianSample sample)
        {
            if (Before(sample, first)) first = sample;
            if (Before(last, sample)) last = sample;
            if (sample.Value < min.Value || (sample.Value == min.Value && Before(sample, min))) min = sample;
            if (sample.Value > max.Value || (sample.Value == max.Value && Before(sample, max))) max = sample;
        }

        private static bool Before(HistorianSample a, HistorianSample b)
        {
            return a.Utc < b.Utc || (a.Utc == b.Utc && a.Line < b.Line);
        }

        internal IEnumerable<HistorianSample> Samples()
        {
            yield return first;
            yield return last;
            yield return min;
            yield return max;
        }
    }

    internal sealed class HistorianTrendBuckets
    {
        private const int BucketsPerSeries = 96;
        private long width = TimeSpan.TicksPerSecond;
        private long earliest = long.MaxValue, latest = long.MinValue;

        internal double Seconds { get { return latest == long.MinValue ? 0 : (double)width / TimeSpan.TicksPerSecond; } }

        internal void Add(IEnumerable<HistorianAccumulator> series, HistorianAccumulator selected, long utc, double value, int line)
        {
            earliest = Math.Min(earliest, utc);
            latest = Math.Max(latest, utc);
            int shift = 0;
            while (latest / width - earliest / width >= BucketsPerSeries) { width *= 2; shift++; }
            if (shift > 0)
                foreach (var item in series) item.MergeBins(shift);
            selected.Add(utc / width, new HistorianSample(utc, line, value));
        }
    }
}
