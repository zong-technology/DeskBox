using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace DeskBox.Integration.OpcUa
{
    // One UA TCP connection, one outstanding request. SecurityPolicy None only.
    internal sealed class UaChannel : IDisposable
    {
        internal const string None = "http://opcfoundation.org/UA/SecurityPolicy#None";
        internal const int MessageLimit = 4 * 1024 * 1024;
        private const int BufferSize = 65536, ChunkLimit = 128;
        private readonly TcpClient tcp;
        private readonly int timeout;
        private NetworkStream stream;
        private int sendSize = BufferSize, receiveSize = BufferSize;
        private uint channel, token, sequence, request, lastSequence, maxChunks;
        private uint maxRequest = MessageLimit;
        private bool received, subscription;
        private int aborted;
        private readonly object sending = new object();
        internal string Authentication = "ns=0;i=0";

        internal UaChannel(Uri uri, int timeoutMs)
        {
            timeout = timeoutMs;
            tcp = new TcpClient(uri.HostNameType == UriHostNameType.IPv6 ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork);
        }

        public void Dispose() { tcp.Close(); }

        // Cancel can arrive while Publish is blocked waiting for a response.
        // Never interleave writes or wait for a reply on a compromised stream.
        // If the socket is writable, ask the server to drop the session and
        // all its subscriptions before closing TCP. Otherwise lifetime applies.
        internal void Abort()
        {
            if (Interlocked.Exchange(ref aborted, 1) != 0) return;
            try
            {
                if (!Monitor.TryEnter(sending)) return;
                try
                {
                    if (!subscription) return;
                    subscription = false;
                    tcp.SendTimeout = 100;
                    SendRequest("MSG", 473, w => w.Write(true));
                    tcp.Client.Close(100); // bounded linger for the final request
                }
                finally { Monitor.Exit(sending); }
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
            finally { Dispose(); }
        }

        internal void Open(Uri uri, CancellationToken deadline)
        {
            var pending = tcp.BeginConnect(uri.DnsSafeHost, uri.Port < 0 ? 4840 : uri.Port, null, null);
            using (var ready = pending.AsyncWaitHandle)
            {
                WaitHandle.WaitAny(new[] { ready, deadline.WaitHandle });
                deadline.ThrowIfCancellationRequested();
                tcp.EndConnect(pending);
            }
            tcp.NoDelay = true;
            stream = tcp.GetStream();
            using (var w = new UaWriter())
            {
                w.Write(0); w.Write(BufferSize); w.Write(BufferSize); w.Write(MessageLimit); w.Write(ChunkLimit);
                w.Text(uri.OriginalString);
                Send("HEL", 'F', w.Bytes());
            }
            char flag;
            using (var ack = Receive("ACK", out flag))
            {
                UaReader.Require(flag == 'F', "ACK");
                if (ack.ReadUInt32() != 0) throw new UaException(0x80be0000, "ACK version");
                uint receive = ack.ReadUInt32(), send = ack.ReadUInt32();
                UaReader.Require(receive >= 8192 && send >= 8192, "ACK buffers");
                sendSize = (int)Math.Min(receive, BufferSize);
                receiveSize = (int)Math.Min(send, BufferSize);
                LimitRequest(ack.ReadUInt32());
                maxChunks = ack.ReadUInt32();
                ack.End();
            }

            using (var r = Request(446, 449, w =>
            {
                w.Write(0); w.Write(0); w.Write(1); // version, Issue, MessageSecurityMode.None
                w.Blob(null); w.Write(600000);
            }))
            {
                UaReader.Require(r.ReadUInt32() == 0 && channel != 0 && r.ReadUInt32() == channel, "OPN channel");
                token = r.ReadUInt32();
                r.Time();
                UaReader.Require(token != 0 && r.ReadUInt32() > 0, "OPN token");
                r.Blob();
                r.End();
            }
        }

        internal void LimitRequest(uint limit)
        {
            if (limit > 0) maxRequest = Math.Min(maxRequest, limit);
        }

        private void Send(string type, char flag, byte[] body)
        {
            using (var frame = new UaWriter())
            {
                frame.Write(Encoding.ASCII.GetBytes(type + flag));
                frame.Write(8 + body.Length);
                frame.Write(body);
                frame.BaseStream.Position = 0;
                frame.BaseStream.CopyTo(stream);
            }
        }

        private byte[] Exact(int size)
        {
            var data = new byte[size];
            for (int pos = 0; pos < size; )
            {
                int n = stream.Read(data, pos, size - pos);
                if (n == 0) throw new UaException(0x80ae0000, "OPC UA TCP EOF");
                pos += n;
            }
            return data;
        }

        private UaReader Receive(string expected, out char flag)
        {
            byte[] header = Exact(8);
            string type = Encoding.ASCII.GetString(header, 0, 3);
            flag = (char)header[3];
            int size = BitConverter.ToInt32(header, 4);
            if (size > receiveSize) throw new UaException(0x80800000, "OPC UA TCP");
            UaReader.Require(size >= 8, "MessageSize");
            if (type == "ERR")
            {
                using (var r = new UaReader(Exact(size - 8)))
                {
                    uint code = r.ReadUInt32();
                    r.Text(); // Do not forward arbitrary server text to UI/logs.
                    throw new UaException(code, "OPC UA TCP ERR", true);
                }
            }
            if (type != expected) throw new UaException(0x807e0000, "OPC UA TCP · " + expected);
            return new UaReader(Exact(size - 8));
        }

        private void Transmit(string type, byte[] payload)
        {
            int capacity = sendSize - 24;
            int count = (payload.Length + capacity - 1) / capacity;
            if (payload.Length > maxRequest || (maxChunks > 0 && count > maxChunks) || count > ChunkLimit)
                throw new UaException(0x80b80000, "OPC UA");
            for (int start = 0; start < payload.Length; start += capacity)
            {
                using (var chunk = new UaWriter())
                {
                    chunk.Write(channel);
                    if (type == "OPN")
                    {
                        chunk.Text(None); chunk.Blob(null); chunk.Blob(null);
                    }
                    else chunk.Write(token);
                    chunk.Write(++sequence); chunk.Write(request);
                    int bytes = Math.Min(capacity, payload.Length - start);
                    chunk.Write(payload, start, bytes);
                    Send(type, start + bytes == payload.Length ? 'F' : 'C', chunk.Bytes());
                }
            }
        }

        private byte[] Response(string type, uint sent)
        {
            using (var body = new MemoryStream())
            {
                for (int i = 0; i < ChunkLimit; i++)
                {
                    char flag;
                    using (var chunk = Receive(type, out flag))
                    {
                        uint id = chunk.ReadUInt32();
                        if (type == "OPN")
                        {
                            UaReader.Require(flag == 'F', "OPN chunk");
                            if (chunk.Text() != None || !Empty(chunk.Blob()) || !Empty(chunk.Blob()))
                                throw new UaException(0x80550000, "BLOCKED · 仅支持 SecurityPolicy None");
                            channel = id;
                        }
                        else
                        {
                            if (id != channel) throw new UaException(0x80220000, "MSG channel");
                            if (chunk.ReadUInt32() != token) throw new UaException(0x80870000, "MSG token");
                        }
                        uint number = chunk.ReadUInt32();
                        if (received && number != unchecked(lastSequence + 1) && !(lastSequence > uint.MaxValue - 1024 && number < 1024))
                            throw new UaException(0x80880000, "OPC UA");
                        received = true;
                        lastSequence = number;
                        UaReader.Require(chunk.ReadUInt32() == sent, "RequestId");
                        if (flag == 'A') throw new UaException(chunk.ReadUInt32(), "OPC UA abort", true);
                        UaReader.Require(flag == 'C' || flag == 'F', "ChunkType");
                        if (body.Length + chunk.Remaining > MessageLimit) break;
                        chunk.BaseStream.CopyTo(body);
                        if (flag == 'F') return body.ToArray();
                    }
                }
            }
            throw new UaException(0x80b90000, "OPC UA chunks");
        }

        private static bool Empty(byte[] value) { return value == null || value.Length == 0; }

        // Part 6 DefaultBinary service IDs. No generic passthrough to other services.
        internal UaReader Request(uint service, uint expected, Action<UaWriter> encode)
        {
            switch (service)
            {
                case 446: case 452: case 461: case 467: case 473: case 527: case 533: case 631: break;
                case 787: case 751: case 826: case 847: break; // CreateSubscription/MonitoredItems, Publish, DeleteSubscriptions
                default: throw new UaException(0x803b0000, "BLOCKED · 只读服务白名单");
            }
            string type = service == 446 ? "OPN" : service == 452 ? "CLO" : "MSG";
            uint sent;
            lock (sending)
            {
                SendRequest(type, service, encode);
                sent = request;
                if (service == 787) subscription = true;
                if (service == 473) subscription = false;
            }
            if (type == "CLO") return null; // no CloseSecureChannel response on UA TCP
            var r = new UaReader(Response(type, sent));
            try
            {
                string response = r.Node();
                UaReader.Require(response == "ns=0;i=" + expected || response == "ns=0;i=397", "ResponseType");
                r.Time();
                UaReader.Require(r.ReadUInt32() == sent, "RequestHandle");
                uint code = r.ReadUInt32();
                if ((code >> 30) != 0) throw new UaException(code, "OPC UA service " + service, true);
                UaReader.Require(response != "ns=0;i=397", "ServiceFault");
                r.Diagnostic();
                for (int i = r.Count(); i > 0; i--) r.Text();
                r.SkipExtension();
                return r;
            }
            catch { r.Dispose(); throw; }
        }

        private void SendRequest(string type, uint service, Action<UaWriter> encode)
        {
            using (var w = new UaWriter())
            {
                w.Numeric(service);
                w.Node(Authentication);
                w.Write(DateTime.UtcNow.ToFileTimeUtc());
                w.Write(++request);
                w.Write(0); w.Text(null); w.Write(timeout);
                w.Numeric(0); w.Write((byte)0);
                encode(w);
                Transmit(type, w.Bytes());
            }
        }

        internal void Close()
        {
            using (var r = Request(473, 476, w => w.Write(true))) r.End();
            Authentication = "ns=0;i=0";
            Request(452, 455, w => { });
        }
    }
}
