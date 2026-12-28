using System;
using System.Globalization;
using System.Linq;

namespace DeskBox.Engineering
{
    // Shared by the offline catalog and the wire encoder. String identifiers are case sensitive.
    internal static class CommunicationAddress
    {
        internal static string CanonicalNode(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length < 3 || value.Length > 4096 || value.Any(char.IsControl)) throw new ArgumentException("NodeId 为空、过长或含控制字符。");
            string prefix = "ns=0;";
            if (value.StartsWith("ns=", StringComparison.Ordinal) || value.StartsWith("nsu=", StringComparison.Ordinal))
            {
                int end = value.IndexOf(';');
                if (end < 0) throw new ArgumentException("NodeId 命名空间后需要分号。");
                if (value.StartsWith("ns=", StringComparison.Ordinal))
                    prefix = "ns=" + Number(value.Substring(3, end - 3), "NodeId 命名空间", 65535).ToString(CultureInfo.InvariantCulture) + ";";
                else
                {
                    string uri = value.Substring(4, end - 4);
                    Uri parsed;
                    if (!Uri.TryCreate(uri, UriKind.Absolute, out parsed) || !parsed.IsWellFormedOriginalString())
                        throw new ArgumentException("NodeId 的 nsu 必须为绝对 URI。");
                    prefix = "nsu=" + uri + ";";
                }
                value = value.Substring(end + 1);
            }
            if (value.Length < 3 || value[1] != '=') throw new ArgumentException("NodeId 必须有 i=、s=、g= 或 b= 标识。");
            string identifier = value.Substring(2);
            switch (value[0])
            {
                case 'i': identifier = Number(identifier, "NodeId 数值", uint.MaxValue).ToString(CultureInfo.InvariantCulture); break;
                case 's': break;
                case 'g':
                    Guid guid;
                    if (!Guid.TryParseExact(identifier, "D", out guid)) throw new ArgumentException("NodeId GUID 格式无效。");
                    identifier = guid.ToString("D"); break;
                case 'b':
                    try
                    {
                        if (identifier.Any(char.IsWhiteSpace)) throw new FormatException();
                        identifier = Convert.ToBase64String(Convert.FromBase64String(identifier));
                    }
                    catch (FormatException) { throw new ArgumentException("NodeId Base64 格式无效。"); }
                    break;
                default: throw new ArgumentException("不支持此 NodeId 标识。");
            }
            return prefix + value.Substring(0, 2) + identifier;
        }

        internal static uint Number(string value, string name, uint max)
        {
            uint number;
            if (value.Any(c => c < '0' || c > '9') || !uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number > max)
                throw new ArgumentException(name + " 应为 0–" + max.ToString(CultureInfo.InvariantCulture) + " 的十进制整数。");
            return number;
        }
    }
}
