// Build with the DeskBox src/**/*.cs sources and -main:OpcUaAccept. No SDK or device required.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using DeskBox;
using DeskBox.AppServices;
using DeskBox.Core;
using DeskBox.Domain;
using DeskBox.Engineering;
using DeskBox.Integration.OpcUa;
using DeskBox.UI;

// Deliberately separate framing, binary primitives and state machine from the client.
internal sealed class UaFixture : IDisposable
{
    private const string None = "http://opcfoundation.org/UA/SecurityPolicy#None";
    private const string Profile = "http://opcfoundation.org/UA-Profile/Transport/uatcp-uasc-uabinary";
    private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
    private readonly Thread worker;
    private readonly string mode;
    private volatile bool stopping;
    private volatile Exception failure;
    private volatile TcpClient peer;
    private uint outgoing, incoming, request, handle, channel, token;
    private string auth;
    private BinaryReader input;
    private NetworkStream stream;
    internal readonly string Url;
    internal int Publishes, Deleted, Aborted;
    internal int Connections, Activated, Closed, Reads, RequestChunks;
    internal readonly ManualResetEventSlim Waiting = new ManualResetEventSlim();
    internal static readonly DateTime Stamp = new DateTime(2026, 6, 1, 2, 3, 4, DateTimeKind.Utc);

    internal UaFixture(string mode = "")
    {
        this.mode = mode;
        listener.Start();
        Url = "opc.tcp://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/rig";
        worker = new Thread(Serve) { IsBackground = true };
        worker.Start();
    }

    private static void Expect(bool ok, string field)
    {
        if (!ok) throw new InvalidDataException("fixture request invalid: " + field);
    }

    private void Serve()
    {
        try
        {
            while (!stopping)
            {
                using (var client = listener.AcceptTcpClient())
                {
                    peer = client;
                    client.NoDelay = true;
                    client.ReceiveTimeout = 8000;
                    stream = client.GetStream();
                    input = new BinaryReader(stream);
                    channel = (uint)Interlocked.Increment(ref Connections) + 100;
                    token = channel + 200;
                    auth = "token-" + channel;
                    incoming = outgoing = request = 0;
                    Console.WriteLine("SOCKET {0} {1} scenario={2}", Url, channel, mode);
                    Session();
                }
            }
        }
        catch (Exception ex) { if (!stopping) failure = ex; }
    }

    private static byte[] Encode(Action<BinaryWriter> write)
    {
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms)) { write(w); return ms.ToArray(); }
    }

    private static void Text(BinaryWriter w, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        w.Write(bytes.Length);
        w.Write(bytes);
    }

    private static byte[] Blob(BinaryReader r)
    {
        int length = r.ReadInt32();
        if (length == -1) return null;
        Expect(length >= 0 && length <= 4194304, "blob");
        byte[] bytes = r.ReadBytes(length);
        Expect(bytes.Length == length, "blob length");
        return bytes;
    }

    private static string Text(BinaryReader r)
    {
        byte[] bytes = Blob(r);
        return bytes == null ? null : Encoding.UTF8.GetString(bytes);
    }

    private static void Id(BinaryWriter w, int id) { w.Write((byte)1); w.Write((byte)0); w.Write((ushort)id); }
    private static void Tag(BinaryWriter w, string id) { w.Write((byte)3); w.Write((ushort)2); Text(w, id); }
    private static string Node(BinaryReader r)
    {
        switch (r.ReadByte())
        {
            case 0: return "0i" + r.ReadByte();
            case 1: return r.ReadByte() + "i" + r.ReadUInt16();
            case 2: return r.ReadUInt16() + "i" + r.ReadUInt32();
            case 3: return r.ReadUInt16() + "s" + Text(r);
            case 4: return r.ReadUInt16() + "g" + new Guid(r.ReadBytes(16));
            case 5: return r.ReadUInt16() + "b" + Convert.ToBase64String(Blob(r));
            default: throw new InvalidDataException("NodeId");
        }
    }

    private static void End(BinaryReader r) { Expect(r.BaseStream.Position == r.BaseStream.Length, "trailing data"); }

    private void Frame(string kind, byte[] data)
    {
        byte[] header = Encoding.ASCII.GetBytes(kind);
        stream.Write(header, 0, 2);
        stream.Write(header, 2, 2);
        byte[] size = BitConverter.GetBytes(data.Length + 8);
        stream.Write(size, 0, 4);
        stream.Write(data, 0, data.Length);
    }

    private BinaryReader Message(string kind)
    {
        var payload = new MemoryStream();
        uint id = 0;
        while (true)
        {
            Expect(Encoding.ASCII.GetString(input.ReadBytes(3)) == kind, kind);
            char flag = (char)input.ReadByte();
            int size = input.ReadInt32();
            Expect(size >= 8 && size <= 8192, "buffer negotiation");
            using (var chunk = new BinaryReader(new MemoryStream(input.ReadBytes(size - 8))))
            {
                if (kind != "HEL")
                {
                    if (kind == "OPN")
                        Expect(chunk.ReadUInt32() == 0 && Text(chunk) == None && Blob(chunk) == null && Blob(chunk) == null, "security policy");
                    else Expect(chunk.ReadUInt32() == channel && chunk.ReadUInt32() == token, "token");
                    Expect(chunk.ReadUInt32() == ++incoming, "sequence");
                    uint current = chunk.ReadUInt32();
                    if (id == 0) id = current;
                    Expect(current == id && current == request + 1, "request");
                }
                chunk.BaseStream.CopyTo(payload);
            }
            if (flag == 'F') break;
            Expect(flag == 'C', "chunk flag");
            Interlocked.Increment(ref RequestChunks);
        }
        request = id;
        payload.Position = 0;
        return new BinaryReader(payload);
    }

    private int Header(BinaryReader r, bool session)
    {
        string name = Node(r);
        Expect(name.StartsWith("0i"), "service id");
        int service = int.Parse(name.Substring(2));
        Expect(Node(r) == (session ? "2s" + auth : "0i0"), "AuthenticationToken");
        Expect(r.ReadInt64() > 0, "timestamp");
        handle = r.ReadUInt32();
        Expect(handle != 0 && r.ReadUInt32() == 0 && Text(r) == null && r.ReadUInt32() > 0 &&
            Node(r) == "0i0" && r.ReadByte() == 0, "RequestHeader");
        Console.WriteLine("  recv service={0} request={1} seq={2}", service, request, incoming);
        return service;
    }

    private void Respond(int service, Action<BinaryWriter> encode, string fault = "", uint status = 0)
    {
        byte[] data = Encode(w =>
        {
            Id(w, service);
            w.Write(Stamp.ToFileTimeUtc());
            w.Write(fault == "handle" ? handle + 1 : handle);
            w.Write(status);
            w.Write((byte)0); w.Write(0); w.Write(new byte[3]);
            encode(w);
        });
        bool open = service == 449;
        int split = service == 634 || service == 829 ? 23 : data.Length;
        for (int pos = 0; pos < data.Length; pos += split)
        {
            int count = Math.Min(split, data.Length - pos);
            Frame((open ? "OPN" : "MSG") + (pos + count == data.Length ? "F" : "C"), Encode(w =>
            {
                w.Write(fault == "channel" ? channel + 1 : channel);
                if (open) { Text(w, None); w.Write(-1); w.Write(-1); }
                else w.Write(fault == "token" ? token + 1 : token);
                w.Write(fault == "sequence" ? outgoing + 2 : ++outgoing);
                w.Write(fault == "request" ? request + 1 : request);
                w.Write(data, pos, count);
            }));
            if (fault != "" && fault != "handle") break;
        }
    }

    private void Session()
    {
        using (var r = Message("HEL"))
        {
            Expect(r.ReadInt32() == 0 && r.ReadInt32() >= 8192 && r.ReadInt32() >= 8192 &&
                r.ReadInt32() > 0 && r.ReadInt32() > 0 && Text(r) == Url, "HEL endpoint");
            End(r);
        }
        if (mode == "stall")
        {
            Waiting.Set();
            Expect(stream.ReadByte() == -1, "timeout before ACK");
            return;
        }
        if (mode == "ERR") { Frame("ERRF", Encode(w => { w.Write(0x80830000u); Text(w, "endpoint"); })); return; }
        Frame("ACKF", Encode(w => { w.Write(0); w.Write(8192); w.Write(8192); w.Write(1048576); w.Write(128); }));
        using (var r = Message("OPN"))
        {
            Expect(Header(r, false) == 446 && r.ReadUInt32() == 0 && r.ReadUInt32() == 0 &&
                r.ReadInt32() == 1 && Blob(r) == null && r.ReadUInt32() > 0, "OpenSecureChannel");
            End(r);
        }
        Respond(449, w => { w.Write(0); w.Write(channel); w.Write(token); w.Write(Stamp.ToFileTimeUtc()); w.Write(600000); w.Write(-1); });
        using (var r = Message("MSG"))
        {
            Expect(Header(r, false) == 461 && Text(r).StartsWith("urn:") && Text(r) != null &&
                r.ReadByte() == 2 && Text(r).Length > 0 && r.ReadInt32() == 1, "client");
            Expect(Text(r) == null && Text(r) == null && r.ReadInt32() == 0 &&
                Text(r) == null && Text(r) == Url && Text(r).Length > 0 && Blob(r).Length == 32 &&
                Blob(r) == null && r.ReadDouble() > 0 && r.ReadUInt32() > 0, "CreateSession");
            End(r);
        }
        Respond(464, w =>
        {
            Id(w, 222); Tag(w, auth); w.Write(60000d); w.Write(-1); w.Write(-1);
            w.Write(2);
            Endpoint(w, 3, 0, "wrong-endpoint");
            Endpoint(w, mode == "sign" ? 2 : 1, mode == "login" ? 1 : 0, "guest-" + channel);
            w.Write(0); w.Write(-1); w.Write(-1); w.Write(1048576);
        });
        if (mode == "sign" || mode == "login")
        {
            Expect(stream.ReadByte() == -1, "blocked before ActivateSession");
            return;
        }
        using (var r = Message("MSG"))
        {
            Expect(Header(r, true) == 467 && Text(r) == null && Blob(r) == null && r.ReadInt32() == 0 &&
                r.ReadInt32() == 0 && Node(r) == "0i321" && r.ReadByte() == 1, "ActivateSession");
            using (var body = new BinaryReader(new MemoryStream(Blob(r))))
            {
                Expect(Text(body) == "guest-" + channel, "server anonymous policy id");
                End(body);
            }
            Expect(Text(r) == null && Blob(r) == null, "UserTokenSignature");
            End(r);
        }
        Interlocked.Increment(ref Activated);
        Respond(470, w => { w.Write(-1); w.Write(0); w.Write(0); });
        while (true)
        {
            using (var r = Message("MSG"))
            {
                switch (Header(r, true))
                {
                    case 787: if (!Subscription(r)) return; break;
                    case 631: if (!Read(r)) return; break;
                    case 527: if (!Browse(r)) return; break;
                    case 533:
                        Expect(!r.ReadBoolean() && r.ReadInt32() == 1 && Blob(r).SequenceEqual(new byte[] { 9, 7 }), "BrowseNext");
                        End(r);
                        Page(true);
                        break;
                    case 473:
                        Expect(r.ReadBoolean(), "CloseSession.deleteSubscriptions");
                        End(r);
                        Respond(476, w => { });
                        using (var close = Message("CLO"))
                        {
                            Expect(Header(close, false) == 452, "CloseSecureChannel");
                            End(close);
                        }
                        Interlocked.Increment(ref Closed);
                        return;
                    default: throw new InvalidDataException("write or unsupported operation");
                }
            }
        }
    }

    private bool AbortSession()
    {
        using (var close = Message("MSG"))
        {
            Expect(Header(close, true) == 473 && close.ReadBoolean(), "abort CloseSession(deleteSubscriptions)");
            End(close);
        }
        Expect(stream.ReadByte() == -1, "close TCP without waiting for server");
        Interlocked.Increment(ref Aborted);
        return false;
    }

    private bool Subscription(BinaryReader create)
    {
        const uint id = 81;
        double interval = create.ReadDouble();
        uint lifetime = create.ReadUInt32(), keepAlive = create.ReadUInt32();
        Expect(interval == 250 && keepAlive == 4 && lifetime == 24 && create.ReadUInt32() == 16 &&
            create.ReadBoolean() && create.ReadByte() == 0, "CreateSubscription parameters");
        End(create);
        if (mode == "sub-create-wait") { Waiting.Set(); return AbortSession(); }
        if (mode == "sub-fault") { Respond(397, w => { }, "", 0x80770000); return AbortSession(); }
        Respond(790, w => { w.Write(id); w.Write(mode == "sub-invalid" ? double.NaN : 300d); w.Write(30); w.Write(5); });
        if (mode == "sub-invalid") return AbortSession();
        string node;
        uint client;
        using (var item = Message("MSG"))
        {
            Expect(Header(item, true) == 751 && item.ReadUInt32() == id && item.ReadInt32() == 2 &&
                item.ReadInt32() == 1, "CreateMonitoredItems");
            node = Node(item);
            Expect((node == "2sFlow" || node == "2sdelay") && item.ReadUInt32() == 13 && Text(item) == null &&
                item.ReadUInt16() == 0 && Text(item) == null && item.ReadInt32() == 2, "Reporting Value only");
            client = item.ReadUInt32();
            Expect(client != 0 && item.ReadDouble() == -1 && Node(item) == "0i0" && item.ReadByte() == 0 &&
                item.ReadUInt32() == 16 && item.ReadBoolean(), "sampling, filter and queue");
            End(item);
        }
        if (mode == "sub-monitor-wait") { Waiting.Set(); return AbortSession(); }
        Respond(754, w =>
        {
            w.Write(1); w.Write(mode == "sub-item" ? 0x80340000u : 0); w.Write(197);
            w.Write(300d); w.Write(8); w.Write(new byte[3]); w.Write(0);
        });
        if (mode == "sub-item") return AbortSession();
        uint ack = 0, sequence = 1;
        for (int frame = 1; frame <= 5; frame++)
        {
            using (var requestBody = Message("MSG"))
            {
                Expect(Header(requestBody, true) == 826, "Publish");
                Expect(requestBody.ReadInt32() == (ack == 0 ? 0 : 1), "ack count");
                if (ack != 0) Expect(requestBody.ReadUInt32() == id && requestBody.ReadUInt32() == ack, "ack id/sequence");
                End(requestBody);
                Interlocked.Increment(ref Publishes);
            }
            if (frame == 2 && node == "2sdelay")
            {
                Waiting.Set();
                return AbortSession();
            }
            if (frame == 2 && mode == "sub-drop") return false;
            bool keep = mode == "sub-quiet" || frame == 2;
            bool retransmit = !keep && mode != "sub-noqueue";
            Console.WriteLine("  Publish #{0} ack={1} sequence={2} keep={3} queue={4}", frame, ack, sequence, keep, retransmit);
            Respond(829, w =>
            {
                w.Write(mode == "sub-id" ? id + 1 : id);
                w.Write(retransmit ? 1 : 0);
                if (retransmit) w.Write(mode == "sub-queue" ? sequence + 1 : sequence);
                w.Write(frame == 3);
                w.Write(mode == "sub-gap" ? sequence + 1 : mode == "sub-repeat" && frame == 3 ? 1u : sequence);
                w.Write(Stamp.AddSeconds(frame).ToFileTimeUtc());
                w.Write(keep ? -1 : 1);
                if (!keep)
                {
                    Id(w, mode == "sub-status" ? 820 : mode == "sub-extension" ? 916 : 811);
                    w.Write((byte)1);
                    byte[] data = Encode(body =>
                    {
                        if (mode == "sub-status") { body.Write(0x800a0000u); body.Write((byte)0); return; }
                        body.Write(mode == "sub-overflow" ? 17 : frame == 3 ? 2 : 1);
                        body.Write(mode == "sub-handle" ? client + 1 : client);
                        if (frame == 3)
                        {
                            Value(body, "2suncertain");
                            body.Write(client);
                            Value(body, "2sunknownCode");
                        }
                        else
                        {
                            body.Write((byte)13); body.Write((byte)11); body.Write(36.25 + frame);
                            body.Write(Stamp.AddSeconds(frame).ToFileTimeUtc());
                            body.Write(Stamp.AddSeconds(frame + 1).ToFileTimeUtc());
                        }
                        body.Write(0);
                        if (mode == "sub-trailing") body.Write((byte)0);
                    });
                    w.Write(data.Length);
                    w.Write(data);
                }
                w.Write(ack == 0 || mode == "sub-ack-count" ? 0 : 1);
                if (ack != 0 && mode != "sub-ack-count") w.Write(mode == "sub-ack" ? 0x807a0000u : 0);
                w.Write(0);
            });
            if ((frame == 1 && new[] { "sub-id", "sub-handle", "sub-gap", "sub-queue", "sub-extension", "sub-status", "sub-trailing", "sub-overflow" }.Contains(mode))
                || (frame == 2 && (mode == "sub-ack" || mode == "sub-ack-count")) ||
                (frame == 3 && mode == "sub-repeat")) return AbortSession();
            ack = retransmit ? sequence : 0;
            if (!keep) sequence++;
        }
        using (var deletion = Message("MSG"))
        {
            Expect(Header(deletion, true) == 847 && deletion.ReadInt32() == 1 &&
                deletion.ReadUInt32() == id, "DeleteSubscriptions only created id");
            End(deletion);
        }
        if (mode == "sub-delete-wait") { Waiting.Set(); return AbortSession(); }
        Respond(850, w => { w.Write(1); w.Write(mode == "sub-delete" ? 0x80280000u : 0); w.Write(0); });
        if (mode == "sub-delete") return AbortSession();
        Interlocked.Increment(ref Deleted);
        return true;
    }

    internal void AwaitAbort(int count)
    {
        if (!SpinWait.SpinUntil(() => Aborted == count || failure != null, 3000)) throw new Exception("missing abort");
        if (failure != null) throw failure;
    }

    private void Endpoint(BinaryWriter w, int security, int kind, string policy)
    {
        Text(w, Url); Text(w, "urn:fixture"); Text(w, "urn:test"); w.Write((byte)0);
        w.Write(0); w.Write(-1); w.Write(-1); w.Write(0); w.Write(-1);
        w.Write(security); Text(w, security == 1 ? None : "http://opcfoundation.org/UA/SecurityPolicy#Basic256Sha256");
        w.Write(1); Text(w, policy); w.Write(kind); w.Write(-1); w.Write(-1); w.Write(-1);
        Text(w, Profile); w.Write((byte)1);
    }

    private bool Read(BinaryReader r)
    {
        Expect(r.ReadDouble() == 0 && r.ReadInt32() == 2, "Read parameters");
        int count = r.ReadInt32();
        Expect(count > 0 && count <= 256, "Read count");
        var nodes = new List<string>();
        for (int i = 0; i < count; i++)
        {
            nodes.Add(Node(r));
            Expect(r.ReadUInt32() == 13 && Text(r) == null && r.ReadUInt16() == 0 && Text(r) == null, "Value attribute");
        }
        End(r);
        Interlocked.Increment(ref Reads);
        string key = nodes[0];
        if (key == "2sdrop") return false;
        if (key == "2sdelay")
        {
            Waiting.Set();
            Expect(stream.ReadByte() == -1, "timeout must close TCP");
            return false;
        }
        if (key == "2slarge")
        {
            byte[] frame = Encoding.ASCII.GetBytes("MSGF").Concat(BitConverter.GetBytes(int.MaxValue)).ToArray();
            stream.Write(frame, 0, 8);
            return false;
        }
        if (key == "2sfault") { Respond(397, w => { }, "", 0x801f0000); return false; }
        if (key.StartsWith("2sbad-"))
        {
            Respond(634, w => { w.Write(1); Value(w, "2sFlow"); w.Write(0); }, key.Substring(6));
            return false;
        }
        Respond(634, w =>
        {
            w.Write(key == "2scount" ? count + 1 : count);
            foreach (string node in nodes) Value(w, node);
            w.Write(0);
        });
        return key != "2scount" && key != "2scomplex";
    }

    private static void Value(BinaryWriter w, string node)
    {
        switch (node)
        {
            case "0i2255":
                w.Write((byte)1); w.Write((byte)140); w.Write(3);
                Text(w, "http://opcfoundation.org/UA/"); Text(w, "urn:server"); Text(w, "urn:rig"); return;
            case "2sFlow":
                w.Write((byte)61); w.Write((byte)11); w.Write(37.25);
                w.Write(Stamp.ToFileTimeUtc()); w.Write((ushort)18);
                w.Write(Stamp.AddSeconds(1).ToFileTimeUtc()); w.Write((ushort)27); return;
            case "300i70000": w.Write((byte)1); w.Write((byte)6); w.Write(-128); return;
            case "2i1000": w.Write((byte)1); w.Write((byte)1); w.Write(true); return;
            case "2g00112233-4455-6677-8899-aabbccddeeff": w.Write((byte)1); w.Write((byte)12); Text(w, "阀门"); return;
            case "2bAQID": w.Write((byte)1); w.Write((byte)15); w.Write(3); w.Write(new byte[] { 3, 2, 1 }); return;
            case "2suncertain": w.Write((byte)3); w.Write((byte)10); w.Write(1.5f); w.Write(0x40900480); return;
            case "2sunknownCode": w.Write((byte)3); w.Write((byte)6); w.Write(999); w.Write(0x8abc1234u); return;
            case "2scomplex": w.Write((byte)1); w.Write((byte)22); w.Write(new byte[3]); return;
            default: w.Write((byte)2); w.Write(0x80340000u); return;
        }
    }

    private bool Browse(BinaryReader r)
    {
        Expect(Node(r) == "0i0" && r.ReadInt64() == 0 && r.ReadInt32() == 0 &&
            r.ReadInt32() == 256 && r.ReadInt32() == 1, "Browse view");
        string node = Node(r);
        Expect(r.ReadInt32() == 0 && Node(r) == "0i33" && r.ReadBoolean() && r.ReadInt32() == 0 &&
            r.ReadInt32() == 63, "Browse forward hierarchical");
        End(r);
        if (node != "0i85")
        {
            Respond(530, w => { w.Write(1); w.Write(0x80340000u); w.Write(-1); w.Write(0); w.Write(0); });
            return false;
        }
        Page(false);
        return true;
    }

    private void Page(bool next)
    {
        Respond(next ? 536 : 530, w =>
        {
            w.Write(1); w.Write(0);
            if (next) w.Write(-1);
            else { w.Write(2); w.Write(new byte[] { 9, 7 }); }
            w.Write(1);
            Id(w, 35); w.Write(true);
            if (next) { w.Write((byte)0x81); w.Write((byte)0); w.Write((ushort)1000); Text(w, "urn:rig"); }
            else Tag(w, "Flow");
            w.Write((ushort)2); Text(w, next ? "Valve" : "Flow");
            w.Write((byte)3); Text(w, "zh-CN"); Text(w, next ? "阀门" : "流量");
            w.Write(2); Id(w, 63); w.Write(0);
        });
    }

    internal void AwaitClose(int expected)
    {
        if (!SpinWait.SpinUntil(() => Closed == expected || failure != null, 3000)) throw new Exception("missing CLO");
        if (failure != null) throw failure;
    }

    public void Dispose()
    {
        stopping = true;
        listener.Stop();
        if (peer != null) peer.Close();
        if (!worker.Join(3000)) throw new TimeoutException("fixture worker");
        Waiting.Dispose();
        if (failure != null) throw new Exception("fixture failure", failure);
    }
}

internal static class OpcUaAccept
{
    private static int checks;
    private static readonly CancellationToken None = CancellationToken.None;
    private sealed class States : List<UaConnectionState>, IProgress<UaConnectionState>
    {
        public void Report(UaConnectionState value) { Add(value); }
    }

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
        checks++;
    }

    private static void Reject<T>(Action action, string name) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, name); return; }
        throw new Exception("Expected " + typeof(T).Name + ": " + name);
    }

    private static void Bad(Action action, uint code, bool server, string name)
    {
        try { action(); }
        catch (UaException e)
        {
            Check(e.StatusCode == code && e.FromServer == server, name + " -> " + e.Message);
            return;
        }
        throw new Exception("Expected bad status: " + name);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        string root = Path.Combine(Path.GetTempPath(), "ua-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            if (args.Length == 0)
            {
                Protocol();
                Guard();
                Recovery();
                Subscriptions();
                Integration(root, null);
            }
            else if (args.Length == 2 && args[0] == "--ui") Integration(root, args[1]);
            else if (args.Length == 2 && args[0] == "--open62541") Independent(ushort.Parse(args[1]));
            else throw new ArgumentException("usage: [--ui screenshot.png | --open62541 loopbackPort]");
            Console.WriteLine("PASS " + checks + " OPC UA " + (args.Length == 0 ? "protocol + integration" : args[0] == "--ui" ? "WinForms" : "open62541") +
                " checks, real loopback TCP, synthetic nodes only.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine("FAIL " + ex); return 1; }
        finally { Directory.Delete(root, true); }
    }

    private static void Independent(ushort port)
    {
        string endpoint = "opc.tcp://127.0.0.1:" + port + "/";
        const string node = "nsu=urn:deskbox:open62541;s=Pressure";
        using (var client = new OpcUaReadClient(endpoint))
        using (var cancel = new CancellationTokenSource())
        {
            var frames = new List<UaPublication>();
            client.Connect(None);
            client.Subscribe(node, None, frame =>
            {
                frames.Add(frame);
                Console.WriteLine("TCP {0} subscription={1} sequence={2} published={3:O} changes={4}", endpoint,
                    frame.SubscriptionId, frame.SequenceNumber, frame.PublishUtc, frame.Values.Length);
                foreach (var v in frame.Values)
                    Console.WriteLine("  node={0} status={1} value={2} source={3:O}", v.NodeId, UaStatus.Describe(v.StatusCode),
                        v.Value ?? "(suppressed)", v.SourceUtc);
            });
            client.Close(None);
            var changes = frames.Where(f => f.Values.Length > 0).ToArray();
            var values = changes.SelectMany(f => f.Values).ToList();
            Check(frames.Count == 5 && changes.Length >= 3 && frames.All(f => f.SubscriptionId == frames[0].SubscriptionId),
                "open62541 five Publish responses from one subscription");
            Check(changes.Select((f, i) => f.SequenceNumber == i + 1 && f.PublishUtc.HasValue).All(x => x),
                "open62541 contiguous NotificationMessage sequence");
            Check(values.All(v => v.NodeId == node && v.SourceUtc.HasValue) &&
                values.Where(v => v.Value != null).Select(v => (double)v.Value).Distinct().Count() >= 2,
                "open62541 changing Double values with source timestamps");
            Check(values.Any(v => v.StatusCode == 0 && v.Value != null) && values.Any(v => v.StatusCode == 0x40900000 && v.Value != null)
                && values.Any(v => v.StatusCode == 0x80310000 && v.Value == null), "open62541 good, uncertain and suppressed bad values");
            client.Connect(None);
            int seen = 0;
            Reject<OperationCanceledException>(() => client.Subscribe(node, cancel.Token, f =>
            {
                seen++;
                cancel.CancelAfter(40);
            }), "open62541 interrupt next Publish");
            Check(seen == 1 && client.State == UaConnectionState.Disconnected, "open62541 no late callbacks after cancellation");
        }
    }

    private static void Protocol()
    {
        using (var server = new UaFixture())
        using (var client = new OpcUaReadClient(server.Url))
        {
            Bad(() => client.Read("i=85", None), 0x808a0000, false, "offline read denied");
            client.Connect(None);
            Check(client.State == UaConnectionState.Active && server.Activated == 1, "HEL/ACK OPN CreateSession ActivateSession with non-default policy id");
            var sample = client.Read("ns=2;s=Flow", None);
            Check(sample.Type == "Double" && (double)sample.Value == 37.25 && sample.StatusCode == 0, "chunked Read Flow=37.25 Good");
            Check(sample.SourceUtc == UaFixture.Stamp && sample.ServerUtc == UaFixture.Stamp.AddSeconds(1), "source and server timestamps with picoseconds");
            var batch = client.ReadMany(new[] { "ns=300;i=70000", "ns=2;i=1000", "ns=2;s=flow", "ns=2;g=00112233-4455-6677-8899-aabbccddeeff",
                "nsu=urn:rig;b=AQID", "ns=2;s=uncertain", "ns=2;s=unknownCode" }, None);
            Check((int)batch[0].Value == -128 && (bool)batch[1].Value, "ordered batch, numeric NodeIds and signed/Boolean values");
            Check(batch[2].Value == null && batch[2].StatusCode == 0x80340000 && UaStatus.Describe(batch[2].StatusCode).Contains("Bad_NodeIdUnknown"),
                "case-sensitive bad node is a per-node status");
            Check((string)batch[3].Value == "阀门" && ((byte[])batch[4].Value).SequenceEqual(new byte[] { 3, 2, 1 }) &&
                batch[4].NodeId == "nsu=urn:rig;b=AQID", "GUID, UTF-8, opaque IDs and session NamespaceArray");
            Check((float)batch[5].Value == 1.5f && UaStatus.Quality(batch[5].StatusCode) == "uncertain" &&
                UaStatus.Describe(batch[5].StatusCode).Contains("40900480"), "uncertain value and info bits preserved");
            Check(batch[6].Value == null && batch[6].StatusCode == 0x8abc1234 && UaStatus.Quality(batch[6].StatusCode) == "bad",
                "unknown Bad status preserved, invalid value suppressed");
            var refs = client.Browse("i=85", None);
            Check(refs.Length == 2 && refs[0].ReferenceType == "ns=0;i=35" && refs[0].IsForward && refs[0].NodeId == "ns=2;s=Flow" &&
                refs[0].DisplayName == "流量" && refs[0].BrowseNamespace == 2 && refs[0].BrowseName == "Flow" && refs[0].NodeClass == 2,
                "one level forward Browse with localized names");
            Check(refs[1].NodeId == "nsu=urn:rig;i=1000" && refs[1].TypeDefinition == "ns=0;i=63", "BrowseNext and ExpandedNodeId");
            var longBatch = client.ReadMany(Enumerable.Repeat("ns=2;s=" + new string('x', 180), 60), None);
            Check(longBatch.Length == 60 && longBatch.All(v => v.StatusCode == 0x80340000) && server.RequestChunks > 0,
                "request fragmented to fit ACK receive buffer");
            Reject<ArgumentException>(() => client.ReadMany(new string[0], None), "empty Read rejected");
            Reject<ArgumentException>(() => client.ReadMany(Enumerable.Repeat("i=85", 257), None), "oversize batch rejected");
            Reject<ArgumentException>(() => client.Read("ns=65536;i=5", None), "invalid namespace rejected before wire");
            client.Reconnect(None);
            server.AwaitClose(1);
            Check(server.Activated == 2 && client.State == UaConnectionState.Active, "active reconnect closes old session before reopening");
            client.Close(None);
            server.AwaitClose(2);
            Check(client.State == UaConnectionState.Disconnected && server.Reads == 4, "CloseSession then CLO, no unexpected reads");
        }
    }

    private static void Guard()
    {
        Reject<ArgumentException>(() => new OpcUaReadClient("http://127.0.0.1/"), "wrong scheme blocked");
        Reject<ArgumentException>(() => new OpcUaReadClient("opc.tcp://user:pass@localhost:4840/"), "credentials blocked");
        Check(!typeof(OpcUaReadClient).GetMethods().Any(m => m.Name.StartsWith("Write")), "no client Write method");
        using (var channel = new UaChannel(new Uri("opc.tcp://localhost:4840/"), 1000))
            Bad(() => channel.Request(673, 676, w => { }), 0x803b0000, false, "WriteRequest denied by wire whitelist");
        using (var stalled = new UaFixture("stall"))
        using (var client = new OpcUaReadClient(stalled.Url, 900))
        {
            Bad(() => client.Connect(None), 0x800a0000, false, "timeout awaiting ACK");
            Check(stalled.Waiting.IsSet && client.State == UaConnectionState.Faulted, "connection never became active");
        }
        foreach (string mode in new[] { "sign", "login", "ERR" })
        using (var server = new UaFixture(mode))
        using (var client = new OpcUaReadClient(server.Url))
        {
            Bad(() => client.Connect(None), mode == "sign" ? 0x80550000u : mode == "login" ? 0x80210000u : 0x80830000u,
                mode == "ERR", mode + " rejected");
            Check(client.State == UaConnectionState.Faulted && server.Activated == 0, mode + " never marked active");
        }
    }

    private static void Recovery()
    {
        using (var server = new UaFixture())
        using (var client = new OpcUaReadClient(server.Url, 900))
        {
            client.Connect(None);
            var clock = Stopwatch.StartNew();
            Bad(() => client.Read("ns=2;s=delay", None), 0x800a0000, false, "stalled socket");
            Check(client.State == UaConnectionState.Faulted && clock.ElapsedMilliseconds < 5000 && server.Reads == 1,
                "bounded timeout without hidden retries (" + clock.ElapsedMilliseconds + "ms)");
            client.Reconnect(None);
            Check((double)client.Read("ns=2;s=Flow", None).Value == 37.25 && server.Activated == 2, "fresh channel and session after timeout");
            Bad(() => client.Read("ns=2;s=drop", None), 0x80ae0000, false, "peer EOF");
            client.Reconnect(None);
            Check((double)client.Read("ns=2;s=Flow", None).Value == 37.25 && server.Activated == 3, "fresh channel and session after disconnect");
            using (var cancel = new CancellationTokenSource())
            {
                server.Waiting.Reset();
                var thread = new Thread(() => { if (server.Waiting.Wait(3000)) cancel.Cancel(); });
                thread.Start();
                Reject<OperationCanceledException>(() => client.Read("ns=2;s=delay", cancel.Token), "in-flight read cancellation shuts down socket");
                thread.Join();
                Check(client.State == UaConnectionState.Disconnected, "cancelled session invalidated");
            }
            client.Reconnect(None);
            client.Close(None);
            server.AwaitClose(1);
            Check(server.Activated == 4, "reconnect after cancellation");
        }

        var errors = new Dictionary<string, uint> {
            { "fault", 0x801f0000 }, { "bad-channel", 0x80220000 }, { "bad-token", 0x80870000 },
            { "bad-request", 0x80070000 }, { "bad-sequence", 0x80880000 }, { "bad-handle", 0x80070000 },
            { "large", 0x80800000 }, { "count", 0x80070000 }, { "complex", 0x803d0000 }, { "browse", 0x80340000 }
        };
        foreach (var scenario in errors)
        using (var server = new UaFixture())
        using (var client = new OpcUaReadClient(server.Url))
        {
            client.Connect(None);
            Bad(() =>
            {
                if (scenario.Key == "browse") client.Browse("i=999", None);
                else client.Read("ns=2;s=" + scenario.Key, None);
            }, scenario.Value, scenario.Key == "fault" || scenario.Key == "browse", scenario.Key);
        }
    }

    private static void Subscriptions()
    {
        const string point = "ns=2;s=Flow";
        foreach (var mode in new[] { "sub-noqueue", "sub-quiet" })
        using (var server = new UaFixture(mode))
        using (var client = new OpcUaReadClient(server.Url))
        {
            var frames = new List<UaPublication>();
            client.Connect(None);
            client.Subscribe(point, None, frames.Add);
            client.Close(None);
            server.AwaitClose(1);
            Check(server.Reads == 0 && server.Deleted == 1 && server.Publishes == 5 && frames.Count == 5,
                mode + " bounded Publish without Read, no ACK when queue unavailable, deleted then CLO");
            if (mode == "sub-quiet")
                Check(frames.All(f => f.SequenceNumber == 1 && f.Values.Length == 0), "only keep-alives produce no synthetic values");
        }
        var errors = new Dictionary<string, uint> {
            { "sub-fault", 0x80770000 }, { "sub-invalid", 0x80070000 }, { "sub-item", 0x80340000 },
            { "sub-id", 0x80070000 }, { "sub-handle", 0x80070000 }, { "sub-status", 0x800a0000 },
            { "sub-gap", 0x80880000 }, { "sub-repeat", 0x80880000 }, { "sub-extension", 0x803d0000 },
            { "sub-trailing", 0x80070000 }, { "sub-overflow", 0x80070000 }, { "sub-ack", 0x807a0000 },
            { "sub-queue", 0x80070000 }, { "sub-ack-count", 0x80070000 }, { "sub-delete", 0x80280000 }, { "sub-drop", 0x80ae0000 }
        };
        foreach (var pair in errors)
        using (var server = new UaFixture(pair.Key))
        using (var client = new OpcUaReadClient(server.Url))
        {
            client.Connect(None);
            int seen = 0;
            bool remote = new[] { "sub-fault", "sub-item", "sub-status", "sub-ack", "sub-delete" }.Contains(pair.Key);
            Bad(() => client.Subscribe(point, None, message => seen++), pair.Value, remote, pair.Key);
            if (pair.Key != "sub-drop") server.AwaitAbort(1);
            int valid = pair.Key == "sub-delete" ? 5 : pair.Key == "sub-repeat" ? 2 :
                pair.Key.StartsWith("sub-ack") || pair.Key == "sub-drop" ? 1 : 0;
            Check(seen == valid && client.State == UaConnectionState.Faulted && server.Connections == 1 && server.Reads == 0,
                pair.Key + " no invalid callback, session invalidated, no replay");
        }
        foreach (string mode in new[] { "sub-create-wait", "sub-monitor-wait", "sub-delete-wait" })
        using (var server = new UaFixture(mode))
        using (var client = new OpcUaReadClient(server.Url))
        using (var cancel = new CancellationTokenSource())
        {
            client.Connect(None);
            int seen = 0;
            var thread = new Thread(() => { if (server.Waiting.Wait(3000)) cancel.Cancel(); });
            thread.Start();
            Reject<OperationCanceledException>(() => client.Subscribe(point, cancel.Token, message => seen++), mode);
            thread.Join();
            server.AwaitAbort(1);
            Check(client.State == UaConnectionState.Disconnected && server.Connections == 1 &&
                seen == (mode == "sub-delete-wait" ? 5 : 0), mode + " cancelled without replay, CloseSession and EOF");
        }
        using (var server = new UaFixture())
        using (var client = new OpcUaReadClient(server.Url, 800))
        using (var cancel = new CancellationTokenSource())
        {
            int seen = 0;
            client.Connect(None);
            var timer = Stopwatch.StartNew();
            Bad(() => client.Subscribe("ns=2;s=delay", None, message => seen++), 0x800a0000, false, "Publish timeout");
            server.AwaitAbort(1);
            Check(timer.ElapsedMilliseconds < 4000 && seen == 1 && client.State == UaConnectionState.Faulted &&
                server.Connections == 1, "timeout sent CloseSession(true) then EOF after " + timer.ElapsedMilliseconds + "ms");
            server.Waiting.Reset();
            client.Reconnect(None);
            var thread = new Thread(() => { if (server.Waiting.Wait(3000)) cancel.Cancel(); });
            thread.Start();
            Reject<OperationCanceledException>(() => client.Subscribe("ns=2;s=delay", cancel.Token, message => seen++),
                "cancel in-flight Publish");
            thread.Join();
            server.AwaitAbort(2);
            Check(client.State == UaConnectionState.Disconnected && seen == 2 && server.Connections == 2,
                "cancel sent CloseSession(true) then EOF, no callback after cancellation");
            client.Reconnect(None);
            client.Subscribe(point, None, frame => seen++);
            client.Close(None);
            server.AwaitClose(1);
            Check(seen == 7 && server.Deleted == 1 && server.Reads == 0, "explicit fresh session after abort starts sequence at 1");
        }
    }

    private static void SubscriptionService(CommunicationService app, ProjectContext project, ProjectContext foreign,
        string revision, string tagId)
    {
        using (var server = new UaFixture())
        {
            const string node = "nsu=urn:rig;s=Flow";
            var frames = new List<OpcUaUpdate>();
            var denied = new OpcUaSubscriptionConsent(project, revision, "F", node, server.Url, false);
            Reject<UnauthorizedAccessException>(() => app.SubscribeOpcUa(null, None, frames.Add), "missing consent");
            Reject<UnauthorizedAccessException>(() => app.SubscribeOpcUa(denied, None, frames.Add), "unchecked consent");
            Reject<UnauthorizedAccessException>(() => app.SubscribeOpcUa(
                new OpcUaSubscriptionConsent(project, revision, "F", "i=85", server.Url, true), None, frames.Add), "changed NodeId");
            Reject<ArgumentException>(() => app.SubscribeOpcUa(
                new OpcUaSubscriptionConsent(project, revision, "M", node, server.Url, true), None, frames.Add), "Modbus subscription blocked");
            Reject<ArgumentException>(() => app.SubscribeOpcUa(
                new OpcUaSubscriptionConsent(foreign, revision, "F", node, server.Url, true), None, frames.Add), "foreign subscription blocked");
            var cancelled = new OpcUaSubscriptionConsent(project, revision, "F", node, server.Url, true);
            Reject<OperationCanceledException>(() => app.SubscribeOpcUa(cancelled, new CancellationToken(true), frames.Add),
                "pre-cancelled consent");
            Reject<UnauthorizedAccessException>(() => app.SubscribeOpcUa(cancelled, None, frames.Add), "cancelled consent cannot be reused");
            Check(server.Connections == 0 && frames.Count == 0, "all denied before TCP");
            var consent = new OpcUaSubscriptionConsent(project, revision, "F", node, server.Url, true);
            var states = new States();
            app.SubscribeOpcUa(consent, None, frames.Add, states);
            server.AwaitClose(1);
            Reject<UnauthorizedAccessException>(() => app.SubscribeOpcUa(consent, None, frames.Add), "successful consent consumed once");
            Check(server.Connections == 1 && server.Reads == 1 && server.Publishes == 5 && server.Deleted == 1 &&
                states.Last() == UaConnectionState.Disconnected, "one NamespaceArray Read only, five Publish, DeleteSubscriptions and CLO");
            Check(frames.Select(f => f.SequenceNumber).SequenceEqual(new uint[] { 1, 2, 2, 3, 4 }) &&
                frames.All(f => f.SubscriptionId == 81) && frames[1].Samples.Length == 0 &&
                frames[2].MoreNotifications && frames[2].PublishUtc == UaFixture.Stamp.AddSeconds(3),
                "keep-alive does not consume sequence or ACK, MoreNotifications and PublishTime retained");
            var samples = frames.SelectMany(f => f.Samples).ToList();
            Check(samples.Count == 5 && samples.All(v => v.TagId == tagId && v.ProjectId == project.Id && v.PointId == "F" &&
                v.RevisionId == revision && v.Endpoint == server.Url && v.Address == node && v.TimestampUtc.Kind == DateTimeKind.Utc),
                "notification identity scoped to project, point, revision and Tag");
            Check(samples[0].Quality == "good" && (double)samples[0].Value == 37.25 && (double)samples.Last().Value == 41.25 &&
                samples[0].SourceUtc == UaFixture.Stamp.AddSeconds(1) && samples[0].ServerUtc == UaFixture.Stamp.AddSeconds(2),
                "real chunked Publish with changing doubles and both timestamps");
            Check(frames[2].Samples.Length == 2 && samples[1].StatusCode == 0x40900480 && samples[1].Quality == "uncertain" &&
                (float)samples[1].Value == 1.5f && samples[2].Quality == "bad" && samples[2].StatusCode == 0x8abc1234 &&
                samples[2].Value == null, "multiple data changes retain full quality bits, never reuse Bad value");
            Check(!UnifiedTagService.TryWrite(samples[0], "isolated:fixture"), "subscription snapshot rejects write");
        }
    }

    private static void Integration(string root, string screenshot)
    {
        AppPaths.DataDir = Store.DataDir = Directory.CreateDirectory(Path.Combine(root, "data")).FullName;
        var workspace = new WorkspaceStore();
        var a = workspace.Add("Loopback", Directory.CreateDirectory(Path.Combine(root, "A")).FullName, "PLC");
        var b = workspace.Add("Loopback", Directory.CreateDirectory(Path.Combine(root, "B")).FullName, "PLC");
        workspace.SetCurrent(b.Id);
        var foreign = workspace.Context;
        workspace.SetCurrent(a.Id);
        var project = workspace.Context;
        var tags = new TagCenter();
        var tag = tags.Save(project, new EngineeringTag { SystemId = "Rig", TagName = "F-1" }, 0, None);
        var app = new CommunicationService();
        string path = Path.Combine(project.Root, "rig.csv");
        File.WriteAllText(path, "PointId,Protocol,Device,NodeId,TagId,UnitId,Table,Offset,Width\r\n" +
            "F,OPC UA,Rig,nsu=urn:rig;s=Flow," + tag.TagId + ",,,,\r\n" +
            "Root,OPC UA,Rig,i=85,,,,,\r\nMissing,OPC UA,Rig,ns=2;s=missing,,,,,\r\n" +
            "Slow,OPC UA,Rig,ns=2;s=delay,,,,,\r\n" +
            "M,Modbus TCP,Rig,,,1,holding,0,1\r\n");
        var saved = app.Commit(project, app.Preview(project, path, "R1", None), None);
        using (var server = new UaFixture())
        {
            if (screenshot != null) { Ui(project, server, screenshot); return; }
            Reject<ArgumentException>(() => app.ReadOpcUa(foreign, saved.Id, "F", server.Url, None), "foreign revision rejected");
            Reject<ArgumentException>(() => app.ReadOpcUa(project, saved.Id, "M", server.Url, None), "Modbus point rejected");
            Reject<ArgumentException>(() => app.ReadOpcUa(project, saved.Id, "other", server.Url, None), "unknown point rejected");
            Check(server.Connections == 0, "offline import and invalid selection open no socket");
            var before = app.Read(project, None).Stamp;
            var states = new States();
            var value = app.ReadOpcUa(project, saved.Id, "F", server.Url, None, states);
            Check(states.SequenceEqual(new[] { UaConnectionState.Connecting, UaConnectionState.ChannelOpen, UaConnectionState.SessionCreated,
                UaConnectionState.Active, UaConnectionState.Closing, UaConnectionState.Disconnected }), "service reports actual connection lifecycle");
            Check(value.TagId == tag.TagId && value.ProjectId == a.Id && value.PointId == "F" && value.RevisionId == saved.Id &&
                value.Address == "nsu=urn:rig;s=Flow" && value.Endpoint == server.Url && value.Quality == "good" &&
                value.Type == "Double" && (double)value.Value == 37.25 && value.SourceUtc == UaFixture.Stamp, "project point -> unified tag snapshot");
            Check(!UnifiedTagService.TryWrite(value, null) && !UnifiedTagService.TryWrite(value, "isolated:fixture") &&
                !EngineeringEntry.TryOnlineWrite(a.Id, value, "isolated:fixture").Ok, "legacy isolation marker cannot enable UA writes");
            var bad = app.ReadOpcUa(project, saved.Id, "Missing", server.Url, None);
            Check(bad.Quality == "bad" && bad.Value == null && bad.StatusCode == 0x80340000, "bad quality never reuses previous sample");
            Check(app.BrowseOpcUa(project, saved.Id, "Root", server.Url, None).Length == 2, "project point -> BrowseNext");
            server.AwaitClose(3);
            SubscriptionService(app, project, foreign, saved.Id, tag.TagId);
            Check(app.Read(project, None).Stamp == before && tags.Snapshot(project, None).Items.Single().TagId == tag.TagId,
                "one-shot diagnostics leave offline catalog and Tag ledger intact");
        }
    }

    private static void Until(Func<bool> condition)
    {
        var timer = Stopwatch.StartNew();
        while (!condition())
        {
            Application.DoEvents();
            if (timer.ElapsedMilliseconds > 8000) throw new TimeoutException("WinForms condition");
            Thread.Sleep(10);
        }
    }

    private static void Capture(Form form, string path)
    {
        form.Refresh();
        Application.DoEvents();
        using (var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
        using (var screen = Graphics.FromImage(image))
        {
            screen.CopyFromScreen(form.PointToScreen(Point.Empty), Point.Empty, form.ClientSize);
            image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    private static void Ui(ProjectContext project, UaFixture server, string screenshot)
    {
        Application.EnableVisualStyles();
        using (var form = new EngineeringDataForm(project, () => project, null, "通信资料"))
        {
            form.Show();
            Func<string, Control> control = name => form.Controls.Find(name, true).Single();
            var rows = (ListView)control("communication-records");
            var endpoint = (TextBox)control("opcua-endpoint");
            var consent = (CheckBox)control("opcua-consent");
            var read = (Button)control("opcua-read");
            var browse = (Button)control("opcua-browse");
            var subscribe = (Button)control("opcua-subscribe");
            var details = (TextBox)control("communication-details");
            var stop = (Button)control("engineering-data-cancel");
            var status = control("engineering-data-status");
            Until(() => rows.Items.Count == 5 && !stop.Enabled);
            Check(!read.Enabled && !browse.Enabled && server.Connections == 0, "form opens offline");
            endpoint.Text = server.Url;
            rows.Items[4].Selected = true;
            Check(!consent.Enabled && !read.Enabled, "Modbus cannot start OPC UA");
            rows.Items[0].Selected = true;
            Check(consent.Enabled && !read.Enabled, "real endpoint still requires consent");
            subscribe.PerformClick();
            Check(!subscribe.Enabled && server.Connections == 0, "no subscription before authorization");
            consent.Checked = true;
            read.PerformClick();
            Check(stop.Enabled && !read.Enabled && !endpoint.Enabled, "read runs in background and can be cancelled");
            Until(() => !stop.Enabled);
            Console.WriteLine(status.Text + "\n" + details.Text);
            Check(details.Text.Contains("37.25") && details.Text.Contains("Good") && status.Text.Contains("已断开") &&
                !consent.Checked, "actual button -> server -> selected value, consent reset");
            Capture(form, screenshot);
            form.ClientSize = new Size(570, 435);
            Capture(form, Path.ChangeExtension(screenshot, ".narrow.png"));
            form.ClientSize = new Size(960, 630);
            rows.Items[0].Selected = false;
            Check(!read.Enabled && !details.Text.Contains("37.25"), "deselect clears old online result");
            rows.Items[1].Selected = true;
            consent.Checked = true;
            browse.PerformClick();
            Until(() => !stop.Enabled);
            Check(details.Text.Contains("Valve") && details.Text.Contains("Flow"), "actual Browse button shows pages");
            rows.Items[2].Selected = true;
            consent.Checked = true;
            read.PerformClick();
            Until(() => !stop.Enabled);
            Check(details.Text.Contains("Bad_NodeIdUnknown") && !details.Text.Contains("37.25"), "bad status shown without stale value");
            consent.Checked = true;
            endpoint.Text = "";
            Check(!read.Enabled && !consent.Checked && !details.Text.Contains("Bad_NodeIdUnknown"), "endpoint edits clear consent and sample");
            server.AwaitClose(3);
            endpoint.Text = server.Url;
            rows.Items[3].Selected = true;
            consent.Checked = true;
            read.PerformClick();
            Until(() => server.Waiting.IsSet);
            stop.PerformClick();
            Until(() => !stop.Enabled);
            Check(status.Text.Contains("取消") && !consent.Checked && endpoint.Enabled, "cancel button interrupts pending Read");
            rows.Items[0].Selected = true;
            consent.Checked = true;
            Check(subscribe.Enabled && subscribe.TabStop && subscribe.Focus(), "authorized subscription keyboard focus");
            subscribe.PerformClick();
            subscribe.PerformClick();
            Check(stop.Enabled && !subscribe.Enabled && !consent.Checked && !endpoint.Enabled, "consume before work, reject double click");
            Until(() => !stop.Enabled);
            Console.WriteLine(status.Text + "\n" + details.Text);
            server.AwaitClose(4);
            Check(server.Deleted == 1 && server.Publishes == 5 && !subscribe.Enabled && status.Text.Contains("已断开"),
                "actual subscription button -> exactly one bounded subscription and disconnect");
            Check(details.Text.Contains("5/5") && details.Text.Contains("序列号 4") && details.Text.Contains("41.25") &&
                details.Text.Contains("保活") && details.Text.Contains("0x40900480") && details.Text.Contains("0x8ABC1234") &&
                !details.Text.Contains("值 999"),
                "shows data changes, sequence, quality and keep-alive");
            Capture(form, Path.ChangeExtension(screenshot, ".subscription.png"));
            form.ClientSize = new Size(570, 435);
            Capture(form, Path.ChangeExtension(screenshot, ".subscription.narrow.png"));
            Check(form.ClientRectangle.Contains(form.RectangleToClient(subscribe.RectangleToScreen(subscribe.ClientRectangle))) &&
                subscribe.Width >= TextRenderer.MeasureText(subscribe.Text, subscribe.Font).Width, "narrow action fits window and text");
            form.ClientSize = new Size(960, 630);
            using (var rejected = new UaFixture("sub-ack"))
            {
                endpoint.Text = rejected.Url;
                consent.Checked = true;
                subscribe.PerformClick();
                Until(() => !stop.Enabled);
                rejected.AwaitAbort(1);
                Check(status.Text.Contains("0x807A0000") && !details.Text.Contains("37.25") &&
                    !subscribe.Enabled && !consent.Checked, "publish failure displays code and drops partial data");
                endpoint.Text = server.Url;
            }
            rows.Items[3].Selected = true;
            var tab = (TabPage)control("engineering-communication-tab");
            var tabs = (TabControl)tab.Parent;
            for (int i = 1; i <= 4; i++)
            {
                server.Waiting.Reset();
                consent.Checked = true;
                subscribe.PerformClick();
                Until(() => server.Waiting.IsSet && details.Text.Contains("1/5") && details.Text.Contains("37.25"));
                Check(stop.Enabled && !consent.Checked, "live update during pending second Publish #" + i);
                if (i == 1) stop.PerformClick();
                else if (i == 2) rows.Items[0].Selected = true;
                else if (i == 3) tabs.SelectedIndex = 0;
                else form.Close();
                server.AwaitAbort(i);
                if (i == 4) break;
                Until(() => !stop.Enabled);
                Check(!consent.Checked && !details.Text.Contains("37.25") && !subscribe.Enabled && endpoint.Enabled &&
                    status.Text.Contains("取消"), i == 1 ? "cancel stops subscription and clears partial data" :
                    i == 2 ? "changing selection cancels pending subscription and drops stale result" :
                    "leaving the tab cancels pending subscription and invalidates authorization");
                tabs.SelectedTab = tab;
                rows.Items[3].Selected = true;
            }
            Check(server.Aborted == 4 && server.Publishes == 13, "form close cancels without extra Publish or reconnect");
        }
    }
}
