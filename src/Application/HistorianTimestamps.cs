using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DeskBox.AppServices
{
    internal sealed class HistorianTimestamps
    {
        private static readonly string[] LocalFormats =
        {
            "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFFFFFF"
        };

        private static readonly string[] OffsetFormats =
        {
            "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
            "yyyy-MM-dd HH:mm:sszzz", "yyyy-MM-dd HH:mm:ss.FFFFFFFzzz",
            "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
            "yyyy-MM-dd HH:mm:ss'Z'", "yyyy-MM-dd HH:mm:ss.FFFFFFF'Z'"
        };

        private readonly string[] local, offset;
        private readonly TimeZoneInfo zone;

        internal HistorianTimestamps(string format, string zoneId)
        {
            if (!string.IsNullOrWhiteSpace(zoneId))
            {
                try { zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId); }
                catch (TimeZoneNotFoundException) { throw new ArgumentException("找不到源时区：" + zoneId); }
                catch (InvalidTimeZoneException) { throw new ArgumentException("源时区数据无效：" + zoneId); }
            }
            if (string.IsNullOrEmpty(format)) { local = LocalFormats; offset = OffsetFormats; return; }
            if (format.Length > 64 || format.Contains("ffffffff") || format.Contains("FFFFFFFF") || !Regex.IsMatch(format, @"\A(?:yyyy|MM|dd|HH|mm|ss|[-/.: TfF])+(?:zzz)?\z") ||
                new[] { "yyyy", "MM", "dd", "HH", "mm" }.Any(part => !format.Contains(part)))
                throw new ArgumentException("时间格式须包含 yyyy、MM、dd、HH、mm。可加秒、分数秒以及末尾 zzz 时区偏移。");
            bool withOffset = format.EndsWith("zzz", StringComparison.Ordinal);
            local = withOffset ? new string[0] : new[] { format };
            offset = withOffset ? new[] { format } : new string[0];
        }

        internal string Read(string text, out long utc)
        {
            utc = 0;
            text = (text ?? "").Trim();
            if (text.Length == 0) return "missing-time";
            if (text.Length > 128 || text.IndexOf('\0') >= 0) return "invalid-time";
            DateTimeOffset instant;
            if (offset.Length > 0 && DateTimeOffset.TryParseExact(text, offset, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out instant))
            {
                utc = instant.UtcTicks;
                return null;
            }
            DateTime timestamp;
            if (local.Length == 0 || !DateTime.TryParseExact(text, local, CultureInfo.InvariantCulture, DateTimeStyles.None, out timestamp) ||
                timestamp.Kind != DateTimeKind.Unspecified) return "invalid-time";
            if (zone == null) return "timezone-required";
            if (zone.IsInvalidTime(timestamp)) return "invalid-local-time";
            if (zone.IsAmbiguousTime(timestamp)) return "ambiguous-local-time";
            long candidate = timestamp.Ticks - zone.GetUtcOffset(timestamp).Ticks;
            if (candidate < DateTime.MinValue.Ticks || candidate > DateTime.MaxValue.Ticks) return "invalid-time";
            utc = candidate;
            return null;
        }

        internal static string Iso(long utc)
        {
            return new DateTime(utc, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);
        }
    }
}
