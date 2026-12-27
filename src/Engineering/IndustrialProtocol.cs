using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskBox
{
    /// <summary>Industrial protocol reinforcement (E227): PROFIBUS read-only
    /// diagnostics, LAD/FBD intermediate representation, offline simulation.
    /// Online access is read-only by default; writes require an explicit
    /// authorized-isolation marker.</summary>
    public class ProfibusStation { public int Address; public int BaudKbps; public string Name = ""; }
    public class ProfibusDiagnostic { public int Address; public bool Online; public bool Fault; public string Detail = ""; }
    public static class ProfibusDiagnostics
    {
        private static readonly int[] ValidBaud = { 9600, 19200, 45450, 93750, 187500, 500000, 1500000, 3000000, 6000000, 12000000 };
        public static List<string> Validate(IEnumerable<ProfibusStation> stations)
        {
            var errors = new List<string>(); var seen = new HashSet<int>();
            foreach (var s in stations)
            {
                if (s.Address < 0 || s.Address > 126) errors.Add("address out of range 0-126: " + s.Address);
                if (!seen.Add(s.Address)) errors.Add("duplicate address: " + s.Address);
                if (!ValidBaud.Contains(s.BaudKbps * 1000) && !ValidBaud.Contains(s.BaudKbps))
                    errors.Add("invalid baud rate: " + s.BaudKbps);
            }
            return errors;
        }
        // Diagnostic frame: [address, status, faultCode]; status bit0=online, bit1=fault.
        public static ProfibusDiagnostic ParseFrame(byte[] frame)
        {
            if (frame == null || frame.Length < 3) throw new ArgumentException("diagnostic frame too short");
            return new ProfibusDiagnostic
            {
                Address = frame[0],
                Online = (frame[1] & 1) != 0,
                Fault = (frame[1] & 2) != 0,
                Detail = "faultCode=" + frame[2]
            };
        }
        public static bool TryWrite(bool authorizedIsolation, out string message)
        {
            if (!authorizedIsolation) { message = "write blocked: read-only default, authorized isolation marker required"; return false; }
            message = "write allowed under authorized isolation"; return true;
        }
    }
    public class LadRung { public List<string> Contacts = new List<string>(); public string Coil = ""; }
    public class FbdBlock { public string Type = ""; public List<string> Inputs = new List<string>(); public string Output = ""; }
    public static class LadFbdBuilder
    {
        public static List<string> ValidateLad(IEnumerable<LadRung> rungs)
        {
            var errors = new List<string>();
            foreach (var r in rungs)
            {
                if (r.Contacts.Count == 0) errors.Add("rung without contacts");
                if (string.IsNullOrWhiteSpace(r.Coil)) errors.Add("rung without coil");
                if (r.Contacts.Contains(r.Coil)) errors.Add("coil feeds itself: " + r.Coil);
            }
            return errors;
        }
        public static List<string> ValidateFbd(IEnumerable<FbdBlock> blocks)
        {
            var errors = new List<string>(); var outputs = new HashSet<string>();
            foreach (var b in blocks)
            {
                if (b.Type != "AND" && b.Type != "OR" && b.Type != "NOT" && b.Type != "TON")
                    errors.Add("unknown block type: " + b.Type);
                if (b.Type == "NOT" && b.Inputs.Count != 1) errors.Add("NOT needs exactly one input");
                if ((b.Type == "AND" || b.Type == "OR") && b.Inputs.Count < 2) errors.Add(b.Type + " needs >=2 inputs");
                if (!outputs.Add(b.Output)) errors.Add("duplicate output: " + b.Output);
            }
            return errors;
        }
    }
    public class OfflineSimulator
    {
        public Dictionary<string, double> Tags = new Dictionary<string, double>();
        public List<string> Alarms = new List<string>();
        public void Step(string tag, double value, double alarmHigh)
        {
            Tags[tag] = value;
            if (value > alarmHigh) Alarms.Add(tag + " high alarm: " + value + " > " + alarmHigh);
        }
        public bool EvalAnd(params string[] tags) { return tags.All(t => Tags.ContainsKey(t) && Tags[t] != 0); }
    }
}
