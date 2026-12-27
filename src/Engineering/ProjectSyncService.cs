using System;
using System.Collections.Generic;
namespace DeskBox.Engineering {
 public sealed class ProjectSyncService {
  private readonly HashSet<string> _seen=new HashSet<string>(); public readonly List<string> Dead=new List<string>(); public readonly List<string> Conflicts=new List<string>();
  public string Sync(bool bound,string idem,string item,int version,int current){
   if(!bound) throw new UnauthorizedAccessException("unbound_default_deny");
   if(_seen.Contains(idem)) return "duplicate"; _seen.Add(idem);
   if(version==current) Conflicts.Add(item);
   return "ok";
  }
  public string Delete(string k){ return "delete_not_propagated"; }
  public int Process(IEnumerable<string> items,Func<string,bool> ok){ int done=0; foreach(var x in items){ try{ if(ok(x)) done++; else Dead.Add(x); }catch(Exception ex){ global::DeskBox.AppLog.Write("WARN","sync-process",ex.Message); Dead.Add(x); } } return done; }
 }
}
