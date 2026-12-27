using System;
using System.Collections.Generic;
namespace DeskBox.Engineering {
 public sealed class SmartDesktopService {
  public bool NoDuplicateEntries(IEnumerable<string> modes){var s=new HashSet<string>();foreach(var m in modes)if(!s.Add(m))return false;return true;}
  public List<string> Search(string boundProject,string project,List<string> files){
   if(string.IsNullOrEmpty(boundProject)||boundProject!=project)throw new UnauthorizedAccessException("unbound_default_deny");
   var r=new List<string>();foreach(var f in files)if(f.StartsWith(project+":"))r.Add(f);return r;}
  public string Delete(string file){return "delete_isolated:"+file;}
  // E389 dedup: ext group semantics, unified once.
  public bool NoDup(IEnumerable<string> items){return NoDuplicateEntries(items);}
  public int Search(bool bound,string term,IEnumerable<string> items){
   if(!bound)throw new UnauthorizedAccessException("unbound_default_deny");
   int n=0;foreach(var i in items)if(i.Contains(term))n++;return n;}
  public string DeleteNotPropagated(string k){return "delete_not_propagated";}
 }
}
