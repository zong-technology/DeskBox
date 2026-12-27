using System; using System.Collections.Generic;
namespace DeskBox.Engineering {
 public sealed class ProjectCloudBindingService {
  private readonly Dictionary<string,string> _ids=new Dictionary<string,string>();
  public string State { get; private set; } public ProjectCloudBindingService(){State="unbound";}
  public string CreateOnce(string localId){ string v; if(_ids.TryGetValue(localId,out v)) return v; v="proj_"+localId; _ids[localId]=v; return v; }
  public string ResolveOld(string oldId){ string v; return _ids.TryGetValue(oldId,out v)?v:null; }
  public void Pair(){State="pairing";} public void Bind(){State="bound";} public void Revoke(){State="revoked";}
  public string Sync(string key,string value,int version){
   if(State!="bound") throw new UnauthorizedAccessException("unbound_default_deny");
   return key+":"+version+":"+value;
  }
  public bool Conflict(int localVersion,int remoteVersion){ return localVersion==remoteVersion; }
 }
}
