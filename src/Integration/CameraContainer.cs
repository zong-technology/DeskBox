using System;
using System.IO;
using System.Text;
using System.Threading;

namespace DeskBox.Integration
{
    // Read ISO BMFF / QuickTime headers only. An audio-only MP4 is not a video.
    internal static class CameraContainer
    {
        private static uint UInt32(byte[] bytes, int offset)
        {
            return ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16)
                | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
        }

        internal static bool Matches(Stream stream, bool photo, CancellationToken token)
        {
            bool media = false, video = false, meta = false, heif = false;
            foreach (var box in Boxes(stream, 0, stream.Length, token))
            {
                if (box.Type == "mdat" && box.Length > 0) media = true;
                if (box.Type == "meta" && box.Length > 4) meta = true;
                if (photo && box.Type == "ftyp")
                {
                    var brands = new byte[(int)Math.Min(box.Length, 512)];
                    if (stream.Read(brands, 0, brands.Length) != brands.Length) return false;
                    for (int i = 0; i + 4 <= brands.Length; i += 4)
                    {
                        if (i == 4) continue;
                        var brand = Encoding.ASCII.GetString(brands, i, 4);
                        if (brand == "heic" || brand == "heix" || brand == "mif1" || brand == "hevc" || brand == "hevx")
                            heif = true;
                    }
                }
                if (!photo && box.Type == "moov")
                {
                    foreach (var track in Boxes(stream, box.Start, box.End, token))
                        if (track.Type == "trak")
                            foreach (var mdia in Boxes(stream, track.Start, track.End, token))
                                if (mdia.Type == "mdia")
                                    foreach (var handler in Boxes(stream, mdia.Start, mdia.End, token))
                                    {
                                        if (handler.Type != "hdlr" || handler.Length < 12) continue;
                                        stream.Position = handler.Start + 8;
                                        var bytes = new byte[4];
                                        if (stream.Read(bytes, 0, bytes.Length) == 4 && Encoding.ASCII.GetString(bytes) == "vide")
                                            video = true;
                                    }
                }
            }
            return media && (photo ? heif && meta : video);
        }

        private struct Box
        {
            public long Start, End;
            public string Type;
            public long Length { get { return End - Start; } }
        }

        private static System.Collections.Generic.IEnumerable<Box> Boxes(Stream stream, long position, long end, CancellationToken token)
        {
            var bytes = new byte[8];
            while (position < end)
            {
                token.ThrowIfCancellationRequested();
                stream.Position = position;
                if (end - position < 8 || stream.Read(bytes, 0, 8) != 8) throw new InvalidDataException("媒体文件头不完整。");
                long size = UInt32(bytes, 0);
                string type = Encoding.ASCII.GetString(bytes, 4, 4);
                if (size == 0) size = end - position;
                else if (size == 1)
                {
                    if (end - position < 16 || stream.Read(bytes, 0, 8) != 8 || UInt32(bytes, 0) != 0)
                        throw new InvalidDataException("媒体长度字段无效。");
                    size = UInt32(bytes, 4);
                }
                if (size < stream.Position - position || size > end - position)
                    throw new InvalidDataException("媒体文件长度不一致，请检查原件。");
                yield return new Box { Type = type, Start = stream.Position, End = position + size };
                position += size;
            }
        }
    }
}
