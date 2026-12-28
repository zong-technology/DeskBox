using System;
using System.Collections.Generic;

namespace DeskBox.Integration.OpcUa
{
    // One Value attribute on a dedicated session. Message sequence numbers are
    // independent of both the SecureChannel chunk sequence and the request id.
    internal sealed class UaSubscription
    {
        private const uint ClientHandle = 1;
        private const int MaxChanges = 16;
        private readonly UaChannel channel;
        private readonly string node;
        private uint id, acknowledge, next = 1;

        internal UaSubscription(UaChannel channel, string node)
        {
            this.channel = channel;
            this.node = node;
        }

        internal void Create()
        {
            using (var r = channel.Request(787, 790, w =>
            {
                w.Write(250d); w.Write(24u); w.Write(4u); // interval (ms), lifetime, keep-alive
                w.Write(MaxChanges); w.Write(true); w.Write((byte)0);
            }))
            {
                id = r.ReadUInt32();
                double interval = r.ReadDouble();
                uint lifetime = r.ReadUInt32(), keepAlive = r.ReadUInt32();
                UaReader.Require(id != 0 && interval > 0 && !double.IsInfinity(interval) &&
                    keepAlive != 0 && lifetime >= 3UL * keepAlive, "CreateSubscription");
                r.End();
            }
        }

        internal void Monitor(string resolved)
        {
            using (var r = channel.Request(751, 754, w =>
            {
                w.Write(id); w.Write(2); w.Write(1); // both timestamps, one item
                w.Node(resolved); w.Write(13u); w.Text(null); w.Write((ushort)0); w.Text(null);
                w.Write(2); w.Write(ClientHandle); w.Write(-1d); // Reporting, inherit interval
                w.Numeric(0); w.Write((byte)0); // no filter
                w.Write(MaxChanges); w.Write(true);
            }))
            {
                UaReader.Require(r.Count() == 1, "CreateMonitoredItems.Results");
                CheckStatus(r.ReadUInt32(), "CreateMonitoredItems");
                uint item = r.ReadUInt32();
                double sampling = r.ReadDouble();
                uint queue = r.ReadUInt32();
                UaReader.Require(item != 0 && sampling >= 0 && !double.IsInfinity(sampling) &&
                    queue != 0, "MonitoredItem");
                r.SkipExtension();
                r.Diagnostics();
                r.End();
            }
        }

        private static void CheckStatus(uint status, string service)
        {
            if (status >> 30 != 0) throw new UaException(status, service, true);
        }

        internal UaPublication Publish()
        {
            using (var r = channel.Request(826, 829, w =>
            {
                w.Write(acknowledge == 0 ? 0 : 1);
                if (acknowledge != 0) { w.Write(id); w.Write(acknowledge); }
            }))
            {
                UaReader.Require(r.ReadUInt32() == id, "Publish.SubscriptionId");
                int available = r.Count();
                bool queued = false;
                for (int i = 0; i < available; i++)
                    if (r.ReadUInt32() == next) queued = true;
                bool more = r.ReadBoolean();
                uint sequence = r.ReadUInt32();
                if (sequence != next) throw new UaException(0x80880000,
                    "Publish · 预期序列号 " + next + "，收到 " + sequence);
                DateTime? published = r.Time();
                var values = new List<UaValue>();
                for (int i = r.Count(MaxChanges); i > 0; i--) Notification(r, values);
                int results = r.Count(1);
                UaReader.Require(acknowledge == 0 ? results <= 0 : results == 1, "Publish.Results");
                if (results == 1) CheckStatus(r.ReadUInt32(), "Publish.Acknowledgement");
                r.Diagnostics();
                r.End();

                // A keep-alive advertises the next number but does not consume it.
                // Empty AvailableSequenceNumbers means no retransmission queue.
                acknowledge = 0;
                if (values.Count != 0)
                {
                    UaReader.Require(available <= 0 || queued, "Publish.AvailableSequenceNumbers");
                    if (queued) acknowledge = sequence;
                    next = sequence == uint.MaxValue ? 1 : sequence + 1;
                }
                return new UaPublication { SubscriptionId = id, SequenceNumber = sequence,
                    PublishUtc = published, MoreNotifications = more, Values = values.ToArray() };
            }
        }

        private void Notification(UaReader r, List<UaValue> values)
        {
            string type = r.Node();
            UaReader.Require(r.ReadByte() == 1, "NotificationData.Encoding");
            byte[] data = r.Blob();
            UaReader.Require(data != null, "NotificationData.Body");
            using (var body = new UaReader(data))
            {
                if (type == "ns=0;i=820") // StatusChangeNotification
                {
                    uint status = body.ReadUInt32();
                    body.Diagnostic();
                    body.End();
                    throw new UaException(status, "OPC UA 订阅状态变更，已停止", true);
                }
                if (type != "ns=0;i=811") throw new UaException(0x803d0000, "NotificationData");
                int count = body.Count(MaxChanges - values.Count);
                UaReader.Require(count > 0, "DataChangeNotification.MonitoredItems");
                for (int i = 0; i < count; i++)
                {
                    UaReader.Require(body.ReadUInt32() == ClientHandle, "MonitoredItem.ClientHandle");
                    values.Add(body.DataValue(node));
                }
                body.Diagnostics();
                body.End();
            }
        }

        internal void Delete()
        {
            using (var r = channel.Request(847, 850, w => { w.Write(1); w.Write(id); }))
            {
                UaReader.Require(r.Count() == 1, "DeleteSubscriptions.Results");
                CheckStatus(r.ReadUInt32(), "DeleteSubscriptions");
                r.Diagnostics();
                r.End();
            }
        }
    }

    internal sealed class UaPublication
    {
        internal uint SubscriptionId, SequenceNumber;
        internal DateTime? PublishUtc;
        internal bool MoreNotifications;
        internal UaValue[] Values;
    }
}
