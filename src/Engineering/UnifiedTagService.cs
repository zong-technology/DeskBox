using System;
using System.Collections.Generic;
namespace DeskBox.Engineering {
  public sealed class UnifiedTag {
    public string Source; public string Address; public string Type;
    public string Quality; public DateTime TimestampUtc;
  }
  public static class UnifiedTagService {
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
      // Online read-only protection: write requires authorized isolation marker.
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
