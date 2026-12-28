using System;
using System.Collections.Generic;
using DeskBox.Integration.OpcUa;
namespace DeskBox.Engineering {
  public sealed class UnifiedTag {
    public string Source; public string Address; public string Type;
    public string Quality; public DateTime TimestampUtc;
    public string ProjectId, RevisionId, PointId, TagId;
    public object Value;
    public uint StatusCode;
    public DateTime? SourceUtc, ServerUtc;
    public string Endpoint { get; internal set; }
  }
  public static class UnifiedTagService {
    internal static UnifiedTag FromOpcUa(string projectId, string revisionId, string pointId, string tagId,
        string endpoint, UaValue sample) {
      return new UnifiedTag {
        ProjectId = projectId, RevisionId = revisionId, PointId = pointId, TagId = tagId,
        Source = "OPC UA", Endpoint = endpoint, Address = sample.NodeId, Type = sample.Type,
        StatusCode = sample.StatusCode, Quality = UaStatus.Quality(sample.StatusCode), Value = sample.Value,
        SourceUtc = sample.SourceUtc, ServerUtc = sample.ServerUtc, TimestampUtc = DateTime.UtcNow
      };
    }
    public static List<string> ParseFhxModules(string fhx) {
      var mods = new List<string>();
      foreach (var line in (fhx ?? "").Split('\n'))
        if (line.Trim().StartsWith("MODULE")) mods.Add(line.Trim().Substring(6).Trim());
      return mods;
    }
    public static string ModbusException(int code) {
      if (code == 1) return "illegal_function";
      if (code == 2) return "illegal_data_address";
      if (code == 3) return "illegal_data_value";
      if (code == 4) return "slave_failure";
      return "unknown_exception";
    }
    public static bool CheckCrc(int computed, int received) { return computed == received; }
    public static List<string> FindConflicts(IList<UnifiedTag> tags) {
      var seen = new Dictionary<string, string>(); var conflicts = new List<string>();
      foreach (var t in tags) {
        string key = t.Source + ":" + t.Address;
        if (seen.ContainsKey(key) && seen[key] != t.Type) conflicts.Add(key);
        else seen[key] = t.Type;
      }
      return conflicts;
    }
    public static bool TryWrite(UnifiedTag tag, string isolationMarker) {
      // UA snapshots stay read-only even in the legacy isolated-proposal path.
      if (tag == null || tag.Endpoint != null) return false;
      var source = (tag.Source ?? "").Replace(" ", "");
      if (source.Equals("OPCUA", StringComparison.OrdinalIgnoreCase) ||
          source.StartsWith("opc.tcp://", StringComparison.OrdinalIgnoreCase)) return false;
      if (string.IsNullOrEmpty(isolationMarker)) return false;
      return isolationMarker.StartsWith("isolated:");
    }
    public static string QualityName(int opcQuality) {
      if (opcQuality >= 192) return "good";
      if (opcQuality >= 64) return "uncertain";
      return "bad";
    }
  }
}
