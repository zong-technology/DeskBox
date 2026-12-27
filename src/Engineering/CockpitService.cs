using System;
using System.Collections.Generic;
namespace DeskBox.Engineering {
  public static class CockpitService {
    public static Dictionary<string,int> Aggregate(IEnumerable<string> kinds) {
      var counts = new Dictionary<string,int>();
      foreach (var k in kinds) { int c; counts.TryGetValue(k, out c); counts[k] = c + 1; }
      return counts;
    }
    public static bool NoDuplicateEntries(IEnumerable<string> entries) {
      var seen = new HashSet<string>();
      foreach (var e in entries) if (!seen.Add(e)) return false;
      return true;
    }
    public static int Scale(int logical, int percent) { return logical * percent / 100; }
    public static int BatchCount(int total, int batch) { return (total + batch - 1) / batch; }
    // E392 dedup: CockpitExt semantics unified here.
    public static bool NoDup(IEnumerable<string> i) { return NoDuplicateEntries(i); }
    public static double Scale(double v, double f) { return v * f; }
    public static int Batches(int total, int size) { return size <= 0 ? 0 : BatchCount(total, size); }
  }
}
