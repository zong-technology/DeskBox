using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskBox
{
    /// <summary>TIA engineering generation/analysis core (E233). Licensed download BLOCKED.</summary>
    public class TiaVariable { public string Name=""; public string Type="Bool"; public string Address=""; }
    public class TiaEngineeringService
    {
        public static bool ValidCpu(string cpu) { return cpu == "S7-1200" || cpu == "S7-1500"; }
        public static string GenerateScl(string fb, List<TiaVariable> vars)
        {
            var lines = new List<string> { "FUNCTION_BLOCK " + fb, "VAR" };
            lines.AddRange(vars.Select(v => "  " + v.Name + " : " + v.Type + ";"));
            lines.Add("END_VAR"); lines.Add("BEGIN"); lines.Add("END_FUNCTION_BLOCK");
            return string.Join("\n", lines);
        }
        public static List<string> Analyze(List<TiaVariable> vars, List<string> used, Dictionary<string,string> assignments)
        {
            var issues = new List<string>();
            var declared = new HashSet<string>(vars.Select(v => v.Name));
            foreach (var u in used) if (!declared.Contains(u)) issues.Add("undeclared:" + u);
            foreach (var kv in assignments)
            {
                var v = vars.FirstOrDefault(x => x.Name == kv.Key);
                if (v != null && v.Type != kv.Value) issues.Add("type_mismatch:" + kv.Key);
            }
            foreach (var g in vars.Where(v => v.Address != "").GroupBy(v => v.Address))
                if (g.Count() > 1) issues.Add("duplicate_address:" + g.Key);
            return issues;
        }
        public static List<string> ValidateConfig(List<string> devices)
        {
            var issues = new List<string>();
            if (!devices.Any(d => ValidCpu(d))) issues.Add("no_cpu");
            foreach (var g in devices.GroupBy(d => d)) if (g.Count() > 1) issues.Add("duplicate_device:" + g.Key);
            return issues;
        }
        public static string ParseDiagnostic(int code)
        {
            if (code == 0) return "ok";
            if ((code & 0x8000) != 0) return "fault:" + (code & 0x7FFF);
            return "warning:" + code;
        }
    }
    public class DownloadProposal
    {
        public bool Confirmed; public string Receipt = "";
        public string Execute()
        {
            if (!Confirmed) throw new InvalidOperationException("download not confirmed; licensed TIA BLOCKED");
            Receipt = "download-receipt"; return Receipt;
        }
    }
}
