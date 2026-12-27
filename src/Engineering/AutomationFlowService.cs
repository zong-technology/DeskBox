using System;
using System.Collections.Generic;
namespace DeskBox.Engineering {
  public sealed class AutomationFlowService {
    private readonly Dictionary<string,string> _receipts=new Dictionary<string,string>();
    public void CreateFlow(string boundProject,string project) {
      if (string.IsNullOrEmpty(boundProject)||boundProject!=project) throw new UnauthorizedAccessException("unbound_default_deny");
    }
    public bool ReadOnlyStep(string step) { return step!=null && step.StartsWith("read:"); }
    public Dictionary<string,int> Aggregate(IEnumerable<string> items) {
      var d=new Dictionary<string,int>();
      foreach(var i in items){int n; d.TryGetValue(i,out n); d[i]=n+1;}
      return d;
    }
    public void Receipt(string id,string state){_receipts[id]=state;}
    // E386 unified semantics from AutomationFlowExt* (existing APIs unchanged)
    public string Create(bool bound){ if(!bound) throw new UnauthorizedAccessException("unbound_default_deny"); return "created"; }
    public bool Readonly(string step){ return ReadOnlyStep(step); }
    public string Receipt(bool ok){ return ok?"ok":"failed_retry"; }
    public string ReceiptState(string id){string s; return _receipts.TryGetValue(id,out s)?s:"unknown";}
  }
}
