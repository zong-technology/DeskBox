using System;
namespace DeskBox.Engineering {
  // E392 dedup: unified implementation (was IndustrialDiagExt).
  public static class IndustrialDiagService {
    public static string Write(bool bound, string marker) { if (!bound) throw new UnauthorizedAccessException("unbound_default_deny"); if (marker == null || !marker.StartsWith("isolated:")) return "readonly_blocked"; return "proposal_only"; }
    public static string Quality(int q) { return q == 0 ? "good" : q == 1 ? "uncertain" : "bad"; }
    public static int Conflicts(int a, int b) { return a == b ? 1 : 0; }
  }
}
