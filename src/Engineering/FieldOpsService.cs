using System;
using System.Collections.Generic;
namespace DeskBox.Engineering {
 public sealed class FieldOpsService {
  private readonly HashSet<string> _tags=new HashSet<string>();
  private readonly Dictionary<string,string> _events=new Dictionary<string,string>();
  private readonly List<string> _cases=new List<string>();
  public void AddInstrument(string tag){ if(!_tags.Add(tag)) throw new InvalidOperationException("duplicate_tag"); }
  public bool CalibrationDue(int daysLeft){ return daysLeft<=30; }
  public void AddCase(string symptom,string cause,string action){ _cases.Add(symptom+"|"+cause+"|"+action); }
  public List<string> SearchCase(string q){ var r=new List<string>(); foreach(var c in _cases) if(c.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0) r.Add(c); return r; }
  public void Event(string id,string state){ _events[id]=state; }
  public string EventState(string id){ string s; return _events.TryGetValue(id,out s)?s:null; }
  // E383 dedup: unified semantics formerly duplicated in FieldOpsExt/Ext2-Ext5.
  public string AddTag(bool bound,string tag){ if(!bound) throw new UnauthorizedAccessException("unbound_default_deny"); return _tags.Add(tag)?"ok":"duplicate"; }
  public string Next(string state){ return state=="open"?"closed":"open"; }
 }
}
