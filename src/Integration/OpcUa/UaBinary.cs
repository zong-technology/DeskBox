using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace DeskBox.Integration.OpcUa
{
    // Part 6 Binary. BinaryWriter.Write(string) uses a different length encoding.
    internal sealed class UaWriter : BinaryWriter
    {
        internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        internal UaWriter() : base(new MemoryStream()) { }

        internal byte[] Bytes() { return ((MemoryStream)BaseStream).ToArray(); }

        internal void Blob(byte[] bytes)
        {
            Write(bytes == null ? -1 : bytes.Length);
            if (bytes != null) Write(bytes);
        }

        internal void Text(string text) { Blob(text == null ? null : Utf8.GetBytes(text)); }

        internal void Numeric(uint id, ushort ns = 0)
        {
            if (ns == 0 && id <= 255) { Write((byte)0); Write((byte)id); }
            else if (ns <= 255 && id <= 65535) { Write((byte)1); Write((byte)ns); Write((ushort)id); }
            else { Write((byte)2); Write(ns); Write(id); }
        }

        // Only canonical, resolved identifiers or the server's authentication token reach here.
        internal void Node(string node)
        {
            int end = node.IndexOf(';');
            ushort ns = ushort.Parse(node.Substring(3, end - 3), CultureInfo.InvariantCulture);
            string value = node.Substring(end + 3);
            switch (node[end + 1])
            {
                case 'i': Numeric(uint.Parse(value, CultureInfo.InvariantCulture), ns); break;
                case 's': Write((byte)3); Write(ns); Text(value); break;
                case 'g': Write((byte)4); Write(ns); Write(new Guid(value).ToByteArray()); break;
                case 'b': Write((byte)5); Write(ns); Blob(Convert.FromBase64String(value)); break;
                default: throw new ArgumentException("NodeId");
            }
        }
    }

    internal sealed class UaReader : BinaryReader
    {
        private static readonly string[] Types = { "Null", "Boolean", "SByte", "Byte", "Int16", "UInt16", "Int32",
            "UInt32", "Int64", "UInt64", "Float", "Double", "String", "DateTime", "Guid", "ByteString",
            "XmlElement", "NodeId", "ExpandedNodeId", "StatusCode", "QualifiedName", "LocalizedText" };

        internal UaReader(byte[] data) : base(new MemoryStream(data, false)) { }

        internal int Remaining { get { return (int)(BaseStream.Length - BaseStream.Position); } }

        internal static void Require(bool valid, string field)
        {
            if (!valid) throw new UaException(0x80070000, "OPC UA 解码失败 · " + field);
        }

        internal void End() { Require(Remaining == 0, "trailing bytes"); }

        internal int Count(int limit = 65536)
        {
            int count = ReadInt32();
            Require(count >= -1 && count <= limit && count <= Remaining, "Array length");
            return count;
        }

        internal byte[] Blob()
        {
            int size = Count(Remaining);
            return size == -1 ? null : ReadBytes(size);
        }

        internal string Text()
        {
            byte[] bytes = Blob();
            return bytes == null ? null : UaWriter.Utf8.GetString(bytes);
        }

        internal DateTime? Time()
        {
            long ticks = ReadInt64();
            if (ticks <= 0) return null;
            if (ticks >= DateTime.MaxValue.ToFileTimeUtc()) return DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);
            return DateTime.FromFileTimeUtc(ticks);
        }

        internal string Node(bool expanded = false)
        {
            byte mask = ReadByte();
            Require(expanded || (mask & 0xc0) == 0, "NodeId flags");
            ushort ns;
            string id;
            switch (mask & 63)
            {
                case 0: ns = 0; id = "i=" + ReadByte(); break;
                case 1: ns = ReadByte(); id = "i=" + ReadUInt16(); break;
                case 2: ns = ReadUInt16(); id = "i=" + ReadUInt32(); break;
                case 3: ns = ReadUInt16(); id = "s=" + Text(); break;
                case 4: ns = ReadUInt16(); id = "g=" + new Guid(ReadBytes(16)).ToString("D"); break;
                case 5: ns = ReadUInt16(); id = "b=" + Convert.ToBase64String(Blob() ?? new byte[0]); break;
                default: throw new UaException(0x80070000, "NodeId encoding");
            }
            string prefix = (mask & 128) != 0 ? "nsu=" + Text() : "ns=" + ns;
            if ((mask & 64) != 0) prefix = "svr=" + ReadUInt32() + ";" + prefix;
            return prefix + ";" + id;
        }

        internal string Localized()
        {
            byte mask = ReadByte();
            Require(mask <= 3, "LocalizedText");
            if ((mask & 1) != 0) Text();
            return (mask & 2) != 0 ? Text() : null;
        }

        internal void SkipExtension()
        {
            Node();
            byte kind = ReadByte();
            Require(kind <= 2, "ExtensionObject");
            if (kind != 0) Blob();
        }

        internal void Diagnostic()
        {
            for (int depth = 0; depth < 32; depth++)
            {
                byte mask = ReadByte();
                Require(mask < 128, "DiagnosticInfo");
                for (int bit = 1; bit <= 8; bit <<= 1) if ((mask & bit) != 0) ReadInt32();
                if ((mask & 16) != 0) Text();
                if ((mask & 32) != 0) ReadUInt32();
                if ((mask & 64) == 0) return;
            }
            throw new UaException(0x80080000, "DiagnosticInfo depth");
        }

        internal void Diagnostics() { for (int i = Count(); i > 0; i--) Diagnostic(); }

        internal UaValue DataValue(string node)
        {
            var value = new UaValue { NodeId = node, Type = "Null" };
            byte mask = ReadByte();
            Require(mask < 64, "DataValue");
            if ((mask & 1) != 0) Variant(value);
            if ((mask & 2) != 0) value.StatusCode = ReadUInt32();
            if ((mask & 4) != 0) value.SourceUtc = Time();
            if ((mask & 16) != 0) ReadUInt16();
            if ((mask & 8) != 0) value.ServerUtc = Time();
            if ((mask & 32) != 0) ReadUInt16();
            if ((value.StatusCode & 0x80000000) != 0) value.Value = null;
            return value;
        }

        private void Variant(UaValue value)
        {
            byte mask = ReadByte();
            int kind = mask & 63;
            if (kind >= Types.Length || (mask & 64) != 0)
                throw new UaException(0x803d0000, "BLOCKED · Variant 0x" + mask.ToString("X2"));
            bool array = (mask & 128) != 0;
            value.Type = Types[kind] + (array ? "[]" : "");
            if (!array) { value.Value = Scalar(kind); return; }
            Require(kind != 0, "Null[]");
            int count = Count();
            if (count < 0) return;
            var items = new object[count];
            for (int i = 0; i < count; i++) items[i] = Scalar(kind);
            value.Value = items;
        }

        private object Scalar(int kind)
        {
            switch (kind)
            {
                case 0: return null;
                case 1: return ReadBoolean();
                case 2: return ReadSByte();
                case 3: return ReadByte();
                case 4: return ReadInt16();
                case 5: return ReadUInt16();
                case 6: return ReadInt32();
                case 7: return ReadUInt32();
                case 8: return ReadInt64();
                case 9: return ReadUInt64();
                case 10: return ReadSingle();
                case 11: return ReadDouble();
                case 12: case 16: return Text();
                case 13: return Time();
                case 14: return new Guid(ReadBytes(16));
                case 15: return Blob();
                case 17: return Node();
                case 18: return Node(true);
                case 19: return ReadUInt32();
                case 20: return ReadUInt16() + ":" + Text();
                case 21: return Localized();
                default: throw new UaException(0x803d0000, "Variant");
            }
        }
    }
}
