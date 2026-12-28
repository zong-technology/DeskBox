using System;
using System.IO;

namespace DeskBox.Integration.OpcUa
{
    public enum UaConnectionState { Disconnected, Connecting, ChannelOpen, SessionCreated, Active, Closing, Faulted }

    public sealed class UaException : IOException
    {
        public uint StatusCode { get; private set; }
        public bool FromServer { get; private set; }

        internal UaException(uint code, string context, bool fromServer = false, Exception inner = null)
            : base(context + " · " + UaStatus.Describe(code), inner)
        {
            StatusCode = code;
            FromServer = fromServer;
        }
    }

    public static class UaStatus
    {
        public static string Quality(uint code)
        {
            switch (code >> 30)
            {
                case 0: return "good";
                case 1: return "uncertain";
                default: return "bad";
            }
        }

        public static string Describe(uint code)
        {
            return Name(code) + " (0x" + code.ToString("X8") + ")";
        }

        // The low word carries additional information. Never discard it in the result.
        private static string Name(uint code)
        {
            switch (code & 0xffff0000u)
            {
                case 0: return "Good";
                case 0x40000000: return "Uncertain";
                case 0x40900000: return "Uncertain_LastUsableValue";
                case 0x80010000: return "Bad_UnexpectedError";
                case 0x80020000: return "Bad_InternalError";
                case 0x80050000: return "Bad_CommunicationError";
                case 0x80060000: return "Bad_EncodingError";
                case 0x80070000: return "Bad_DecodingError";
                case 0x80080000: return "Bad_EncodingLimitsExceeded";
                case 0x80090000: return "Bad_UnknownResponse";
                case 0x800a0000: return "Bad_Timeout";
                case 0x800b0000: return "Bad_ServiceUnsupported";
                case 0x800d0000: return "Bad_ServerNotConnected";
                case 0x800f0000: return "Bad_NothingToDo";
                case 0x80100000: return "Bad_TooManyOperations";
                case 0x80120000: return "Bad_CertificateInvalid";
                case 0x80130000: return "Bad_SecurityChecksFailed";
                case 0x801a0000: return "Bad_CertificateUntrusted";
                case 0x801f0000: return "Bad_UserAccessDenied";
                case 0x80200000: return "Bad_IdentityTokenInvalid";
                case 0x80210000: return "Bad_IdentityTokenRejected";
                case 0x80220000: return "Bad_SecureChannelIdInvalid";
                case 0x80250000: return "Bad_SessionIdInvalid";
                case 0x80260000: return "Bad_SessionClosed";
                case 0x80270000: return "Bad_SessionNotActivated";
                case 0x80280000: return "Bad_SubscriptionIdInvalid";
                case 0x80310000: return "Bad_NoCommunication";
                case 0x80320000: return "Bad_WaitingForInitialData";
                case 0x80330000: return "Bad_NodeIdInvalid";
                case 0x80340000: return "Bad_NodeIdUnknown";
                case 0x80350000: return "Bad_AttributeIdInvalid";
                case 0x803a0000: return "Bad_NotReadable";
                case 0x803b0000: return "Bad_NotWritable";
                case 0x803d0000: return "Bad_NotSupported";
                case 0x804a0000: return "Bad_ContinuationPointInvalid";
                case 0x804b0000: return "Bad_NoContinuationPoints";
                case 0x804c0000: return "Bad_ReferenceTypeIdInvalid";
                case 0x80540000: return "Bad_SecurityModeRejected";
                case 0x80550000: return "Bad_SecurityPolicyRejected";
                case 0x80560000: return "Bad_TooManySessions";
                case 0x80770000: return "Bad_TooManySubscriptions";
                case 0x80790000: return "Bad_NoSubscription";
                case 0x807a0000: return "Bad_SequenceNumberUnknown";
                case 0x807d0000: return "Bad_TcpServerTooBusy";
                case 0x807e0000: return "Bad_TcpMessageTypeInvalid";
                case 0x807f0000: return "Bad_TcpSecureChannelUnknown";
                case 0x80800000: return "Bad_TcpMessageTooLarge";
                case 0x80830000: return "Bad_TcpEndpointUrlInvalid";
                case 0x80850000: return "Bad_RequestTimeout";
                case 0x80860000: return "Bad_SecureChannelClosed";
                case 0x80870000: return "Bad_SecureChannelTokenUnknown";
                case 0x80880000: return "Bad_SequenceNumberInvalid";
                case 0x808a0000: return "Bad_NotConnected";
                case 0x80ac0000: return "Bad_ConnectionRejected";
                case 0x80ae0000: return "Bad_ConnectionClosed";
                case 0x80b80000: return "Bad_RequestTooLarge";
                case 0x80b90000: return "Bad_ResponseTooLarge";
                case 0x80be0000: return "Bad_ProtocolVersionUnsupported";
                default: return (code >> 30) == 0 ? "Good_Unknown" : (code >> 30) == 1 ? "Uncertain_Unknown" : "Bad_Unknown";
            }
        }
    }

    public sealed class UaValue
    {
        public string NodeId { get; internal set; }
        public string Type { get; internal set; }
        public object Value { get; internal set; }
        public uint StatusCode { get; internal set; }
        public DateTime? SourceUtc { get; internal set; }
        public DateTime? ServerUtc { get; internal set; }
    }

    public sealed class UaReference
    {
        public string ReferenceType { get; internal set; }
        public bool IsForward { get; internal set; }
        public string NodeId { get; internal set; }
        public ushort BrowseNamespace { get; internal set; }
        public string BrowseName { get; internal set; }
        public string DisplayName { get; internal set; }
        public uint NodeClass { get; internal set; }
        public string TypeDefinition { get; internal set; }
    }
}
