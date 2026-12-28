using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using DeskBox.Engineering;

namespace DeskBox.Integration.OpcUa
{
    /// <summary>Short-lived, serialized UA Binary reads. A failed operation is never replayed.</summary>
    public sealed class OpcUaReadClient : IDisposable
    {
        private const string Profile = "http://opcfoundation.org/UA-Profile/Transport/uatcp-uasc-uabinary";
        private readonly object gate = new object();
        private readonly Uri endpoint;
        private readonly int timeout;
        private readonly IProgress<UaConnectionState> progress;
        private volatile UaConnectionState state;
        private UaChannel channel;
        private bool disposed;

        public UaConnectionState State { get { return state; } }

        public OpcUaReadClient(string endpointUrl, int timeoutMs = 5000, IProgress<UaConnectionState> progress = null)
        {
            if (string.IsNullOrEmpty(endpointUrl) || endpointUrl.Length > 4096 ||
                !Uri.TryCreate(endpointUrl, UriKind.Absolute, out endpoint) || endpoint.Scheme != "opc.tcp" ||
                string.IsNullOrEmpty(endpoint.Host) || endpoint.Port == 0 || !endpoint.IsWellFormedOriginalString() ||
                endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                UaWriter.Utf8.GetByteCount(endpointUrl) > 4096)
                throw new ArgumentException("请输入 opc.tcp://主机:端口/路径，不能含凭据、查询或片段。");
            if (timeoutMs < 1 || timeoutMs > 120000) throw new ArgumentOutOfRangeException("timeoutMs");
            timeout = timeoutMs;
            this.progress = progress;
        }

        private void SetState(UaConnectionState next)
        {
            state = next;
            if (progress != null) progress.Report(next);
        }

        public void Connect(CancellationToken token)
        {
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException("OpcUaReadClient");
                if (state == UaConnectionState.Active) return;
                token.ThrowIfCancellationRequested();
                channel = new UaChannel(endpoint, timeout);
                Execute(token, deadline =>
                {
                    SetState(UaConnectionState.Connecting);
                    channel.Open(endpoint, deadline);
                    SetState(UaConnectionState.ChannelOpen);
                    string policy = CreateSession();
                    SetState(UaConnectionState.SessionCreated);
                    Activate(policy);
                    SetState(UaConnectionState.Active);
                    return true;
                });
            }
        }

        public void Reconnect(CancellationToken token)
        {
            lock (gate)
            {
                token.ThrowIfCancellationRequested();
                if (disposed) throw new ObjectDisposedException("OpcUaReadClient");
                if (channel != null)
                {
                    try { Close(token); }
                    catch (UaException) { /* A dead peer cannot acknowledge the old session. */ }
                }
                Connect(token);
            }
        }

        public UaValue Read(string nodeId, CancellationToken token)
        {
            return ReadMany(new[] { nodeId }, token)[0];
        }

        public UaValue[] ReadMany(IEnumerable<string> nodeIds, CancellationToken token)
        {
            if (nodeIds == null) throw new ArgumentNullException("nodeIds");
            string[] nodes = nodeIds.Take(257).Select(CommunicationAddress.CanonicalNode).ToArray();
            if (nodes.Length < 1 || nodes.Length > 256) throw new ArgumentException("请选择 1 至 256 个节点。");
            lock (gate)
            {
                RequireActive();
                return Execute(token, deadline =>
                {
                    var values = ReadResolved(Resolve(nodes));
                    for (int i = 0; i < nodes.Length; i++) values[i].NodeId = nodes[i];
                    return values;
                });
            }
        }

        public UaReference[] Browse(string nodeId, CancellationToken token)
        {
            string node = CommunicationAddress.CanonicalNode(nodeId);
            lock (gate)
            {
                RequireActive();
                return Execute(token, deadline => BrowseResolved(Resolve(new[] { node })[0], deadline));
            }
        }

        // Only the application service starts a subscription, after consuming consent.
        internal const int PublishLimit = 5;

        internal void Subscribe(string nodeId, CancellationToken token, Action<UaPublication> receive)
        {
            string node = CommunicationAddress.CanonicalNode(nodeId);
            lock (gate)
            {
                RequireActive();
                var subscription = new UaSubscription(channel, node);
                Execute(token, deadline =>
                {
                    string resolved = Resolve(new[] { node })[0];
                    deadline.ThrowIfCancellationRequested();
                    subscription.Create();
                    deadline.ThrowIfCancellationRequested();
                    subscription.Monitor(resolved);
                    return true;
                });
                try
                {
                    for (int i = 0; i < PublishLimit; i++)
                    {
                        var message = Execute(token, deadline => subscription.Publish());
                        token.ThrowIfCancellationRequested();
                        receive(message);
                    }
                }
                finally
                {
                    // On a failed exchange Execute has already aborted the session.
                    if (channel != null)
                        Execute(token, deadline => { subscription.Delete(); return true; });
                }
            }
        }

        private void RequireActive()
        {
            if (disposed) throw new ObjectDisposedException("OpcUaReadClient");
            if (state != UaConnectionState.Active) throw new UaException(0x808a0000, "请先连接 OPC UA");
        }

        // The deadline covers the whole operation, including fragmented packets and BrowseNext.
        // Close the captured socket on cancellation, so a stalled synchronous read cannot hold the UI.
        private T Execute<T>(CancellationToken token, Func<CancellationToken, T> operation)
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(timeout);
                try
                {
                    T result;
                    using (deadline.Token.Register(channel.Abort))
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        result = operation(deadline.Token);
                    }
                    deadline.Token.ThrowIfCancellationRequested();
                    return result;
                }
                catch (Exception ex)
                {
                    channel.Abort();
                    channel = null;
                    SetState(token.IsCancellationRequested ? UaConnectionState.Disconnected : UaConnectionState.Faulted);
                    token.ThrowIfCancellationRequested();
                    if (deadline.IsCancellationRequested) throw new UaException(0x800a0000, "OPC UA 超时", false, ex);
                    if (ex is UaException) throw;
                    if (ex is EndOfStreamException || ex is ArgumentException || ex is OverflowException || ex is FormatException)
                        throw new UaException(0x80070000, "OPC UA 解码失败", false, ex);
                    var socket = ex as SocketException ?? ex.InnerException as SocketException;
                    if (socket != null)
                    {
                        var code = socket.SocketErrorCode;
                        uint status = code == SocketError.TimedOut ? 0x800a0000u :
                            code == SocketError.ConnectionRefused ? 0x80ac0000u :
                            code == SocketError.ConnectionReset || code == SocketError.ConnectionAborted ? 0x80ae0000u : 0x80050000u;
                        throw new UaException(status, "OPC UA TCP " + code, false, ex);
                    }
                    if (ex is IOException) throw new UaException(0x80050000, "OPC UA TCP", false, ex);
                    throw;
                }
            }
        }

        private string CreateSession()
        {
            using (var r = channel.Request(461, 464, w =>
            {
                w.Text("urn:deskbox:opcua:client"); w.Text("urn:deskbox");
                w.Write((byte)2); w.Text("DeskBox");
                w.Write(1); w.Text(null); w.Text(null); w.Write(0); // Client, no discovery URLs
                w.Text(null); w.Text(endpoint.OriginalString); w.Text("DeskBox read-only");
                var nonce = new byte[32];
                using (var random = RandomNumberGenerator.Create()) random.GetBytes(nonce);
                w.Blob(nonce); w.Blob(null);
                w.Write(60000d); w.Write(UaChannel.MessageLimit);
            }))
            {
                string session = r.Node();
                channel.Authentication = r.Node();
                UaReader.Require(session != "ns=0;i=0" && channel.Authentication != "ns=0;i=0" &&
                    r.ReadDouble() > 0, "CreateSession");
                r.Blob(); r.Blob(); // nonce and certificate, no trust assertion in None
                string anonymous = null;
                bool foundNone = false;
                for (int i = r.Count(256); i > 0; i--)
                {
                    string url = r.Text();
                    r.Text(); r.Text(); r.Localized(); r.ReadInt32(); r.Text(); r.Text();
                    for (int j = r.Count(); j > 0; j--) r.Text();
                    r.Blob();
                    int mode = r.ReadInt32();
                    string security = r.Text(), policy = null;
                    for (int j = r.Count(256); j > 0; j--)
                    {
                        string id = r.Text();
                        int type = r.ReadInt32();
                        r.Text(); r.Text(); r.Text();
                        if (type == 0 && id != null && policy == null) policy = id;
                    }
                    string transport = r.Text();
                    r.ReadByte();
                    // Endpoint descriptions may advertise a server hostname behind a gateway.
                    // Never follow the advertised URL or select a signed/encrypted endpoint.
                    Uri advertised;
                    if (mode == 1 && security == UaChannel.None && transport == Profile &&
                        Uri.TryCreate(url, UriKind.Absolute, out advertised) && advertised.Scheme == "opc.tcp" &&
                        advertised.AbsolutePath == endpoint.AbsolutePath)
                    {
                        foundNone = true;
                        if (anonymous == null) anonymous = policy;
                    }
                }
                for (int i = r.Count(256); i > 0; i--) { r.Blob(); r.Blob(); }
                r.Text(); r.Blob(); // ServerSignature
                channel.LimitRequest(r.ReadUInt32());
                r.End();
                if (!foundNone) throw new UaException(0x80550000, "BLOCKED · 未公布匹配的 UA TCP None 端点，签名和加密不可用");
                if (anonymous == null) throw new UaException(0x80210000, "BLOCKED · 端点不支持匿名");
                return anonymous;
            }
        }

        private void Activate(string policy)
        {
            using (var r = channel.Request(467, 470, w =>
            {
                w.Text(null); w.Blob(null); w.Write(0); w.Write(0);
                w.Numeric(321); w.Write((byte)1); // AnonymousIdentityToken, binary ExtensionObject
                using (var identity = new UaWriter()) { identity.Text(policy); w.Blob(identity.Bytes()); }
                w.Text(null); w.Blob(null);
            }))
            {
                r.Blob();
                for (int i = r.Count(); i > 0; i--) r.ReadUInt32();
                r.Diagnostics();
                r.End();
            }
        }

        private string[] Resolve(string[] nodes)
        {
            if (!nodes.Any(n => n.StartsWith("nsu=", StringComparison.Ordinal))) return nodes;
            var table = ReadResolved(new[] { "ns=0;i=2255" })[0]; // Server_NamespaceArray
            if ((table.StatusCode >> 30) != 0) throw new UaException(table.StatusCode, "NamespaceArray", true);
            var uris = table.Value as object[];
            UaReader.Require(table.Type == "String[]" && uris != null, "NamespaceArray");
            return nodes.Select(n =>
            {
                if (!n.StartsWith("nsu=", StringComparison.Ordinal)) return n;
                int end = n.IndexOf(';');
                int index = Array.IndexOf(uris, n.Substring(4, end - 4));
                if (index < 0) throw new UaException(0x80330000, "NamespaceArray 中无该 URI");
                return "ns=" + index + n.Substring(end);
            }).ToArray();
        }

        private UaValue[] ReadResolved(string[] nodes)
        {
            using (var r = channel.Request(631, 634, w =>
            {
                w.Write(0d); w.Write(2); w.Write(nodes.Length); // maxAge=0, both timestamps
                foreach (string node in nodes)
                {
                    w.Node(node); w.Write(13); w.Text(null); w.Write((ushort)0); w.Text(null);
                }
            }))
            {
                UaReader.Require(r.Count() == nodes.Length, "Read.Results");
                var data = new UaValue[nodes.Length];
                for (int i = 0; i < nodes.Length; i++) data[i] = r.DataValue(nodes[i]);
                r.Diagnostics();
                r.End();
                return data;
            }
        }

        private UaReference[] BrowseResolved(string node, CancellationToken deadline)
        {
            var items = new List<UaReference>();
            int budget = UaChannel.MessageLimit;
            byte[] continuation = null;
            for (int page = 0; page < 64; page++)
            {
                deadline.ThrowIfCancellationRequested();
                bool next = page > 0;
                using (var r = channel.Request(next ? 533u : 527u, next ? 536u : 530u, w =>
                {
                    if (next) { w.Write(false); w.Write(1); w.Blob(continuation); return; }
                    w.Numeric(0); w.Write(0L); w.Write(0); // default view
                    w.Write(256); w.Write(1);
                    w.Node(node); w.Write(0); w.Numeric(33); w.Write(true); // forward HierarchicalReferences
                    w.Write(0); w.Write(63); // all classes and fields
                }))
                {
                    budget -= r.Remaining;
                    if (budget < 0) throw new UaException(0x80b90000, "Browse 累计结果过大");
                    UaReader.Require(r.Count() == 1, "Browse.Results");
                    uint code = r.ReadUInt32();
                    if ((code >> 30) != 0) throw new UaException(code, "Browse", true);
                    continuation = r.Blob();
                    for (int i = r.Count(256); i > 0; i--)
                    {
                        items.Add(new UaReference { ReferenceType = r.Node(), IsForward = r.ReadBoolean(),
                            NodeId = r.Node(true), BrowseNamespace = r.ReadUInt16(), BrowseName = r.Text(),
                            DisplayName = r.Localized(), NodeClass = r.ReadUInt32(), TypeDefinition = r.Node(true) });
                    }
                    r.Diagnostics();
                    r.End();
                    if (continuation == null || continuation.Length == 0) return items.ToArray();
                }
            }
            throw new UaException(0x80080000, "Browse 超过 64 页");
        }

        public void Close(CancellationToken token)
        {
            lock (gate)
            {
                if (channel != null)
                {
                    SetState(UaConnectionState.Closing);
                    Execute(token, deadline => { channel.Close(); return true; });
                    channel.Dispose();
                    channel = null;
                }
                SetState(UaConnectionState.Disconnected);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                try { if (channel != null) Close(CancellationToken.None); }
                catch (UaException) { /* Explicit Close reports protocol errors. Disposal is best effort. */ }
                finally { disposed = true; }
            }
        }
    }
}
