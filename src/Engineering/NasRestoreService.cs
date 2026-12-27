using System;
namespace DeskBox.Engineering {
  // E392 dedup: unified implementation (was NasRestoreExt).
  public static class NasRestoreService {
    public static string Restore(bool bound) { if (!bound) throw new UnauthorizedAccessException("unbound_default_deny"); return "restored"; }
    public static string Delete(string k) { return "delete_not_propagated"; }
    public static int DiffCount(int a, int b) { return Math.Abs(a - b); }
  }
}
