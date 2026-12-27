using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DeskBox
{
    /// <summary>Pharma validation traceability core (E230). Does not claim regulatory certification.</summary>
    public class TraceRequirement { public string Id=""; public string Kind="URS"; public string Text=""; }
    public class ValidationTraceLink { public string RequirementId=""; public string Design=""; public string Test=""; public string Evidence=""; }
    public class ValidationTestExecution { public string CaseId=""; public string Phase="FAT"; public bool Passed; public string Receipt=""; }
    public class ValidationDeviation { public string Id=""; public string State="open"; public string Capa=""; }
    public class ValidationTraceService
    {
        public List<TraceRequirement> Requirements = new List<TraceRequirement>();
        public List<ValidationTraceLink> Links = new List<ValidationTraceLink>();
        public List<ValidationTestExecution> Executions = new List<ValidationTestExecution>();
        public List<ValidationDeviation> Deviations = new List<ValidationDeviation>();
        public double Coverage()
        {
            if (Requirements.Count == 0) return 1.0;
            var covered = new HashSet<string>(Links.Where(l => l.Design != "" && l.Test != "" && l.Evidence != "").Select(l => l.RequirementId));
            return (double)Requirements.Count(r => covered.Contains(r.Id)) / Requirements.Count;
        }
        public List<string> Uncovered()
        {
            var covered = new HashSet<string>(Links.Where(l => l.Design != "" && l.Test != "" && l.Evidence != "").Select(l => l.RequirementId));
            return Requirements.Where(r => !covered.Contains(r.Id)).Select(r => r.Id).ToList();
        }
        public ValidationTestExecution Execute(string caseId, string phase, bool passed)
        {
            if (phase != "FAT" && phase != "SAT" && phase != "IQ" && phase != "OQ")
                throw new ArgumentException("unknown phase: " + phase);
            var e = new ValidationTestExecution { CaseId = caseId, Phase = phase, Passed = passed,
                Receipt = Fingerprint(caseId + "|" + phase + "|" + passed) };
            Executions.Add(e); return e;
        }
        public bool CloseDeviation(string id)
        {
            var d = Deviations.FirstOrDefault(x => x.Id == id);
            if (d == null || string.IsNullOrWhiteSpace(d.Capa)) return false;
            d.State = "closed"; return true;
        }
        public static string Fingerprint(string content)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(content)).Select(b => b.ToString("x2")));
        }
        public bool VerifyEvidence(string content, string fingerprint) { return Fingerprint(content) == fingerprint; }
        public string ExportReport()
        {
            return "Validation trace report (not a regulatory certification)\nRequirements: " + Requirements.Count
                + "\nCoverage: " + Coverage().ToString("P1") + "\nUncovered: " + string.Join(",", Uncovered())
                + "\nExecutions: " + Executions.Count + "\nOpen deviations: " + Deviations.Count(d => d.State == "open");
        }
    }
}
