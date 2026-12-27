using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
namespace DeskBox.Engineering {
 public sealed class ComplianceService {
  public static List<string> Gaps(IEnumerable<string> required,IEnumerable<string> covered){var c=new HashSet<string>(covered);var g=new List<string>();foreach(var r in required)if(!c.Contains(r))g.Add(r);return g;}
  public static string Fingerprint(string s){using(var sha=SHA256.Create()){var h=sha.ComputeHash(Encoding.UTF8.GetBytes(s));return BitConverter.ToString(h).Replace("-","").ToLowerInvariant();}}
  public static bool Verify(string s,string fp){return Fingerprint(s)==fp;}
  public static Dictionary<string,int> Aggregate(IEnumerable<string> items){var d=new Dictionary<string,int>();foreach(var i in items){int n;d.TryGetValue(i,out n);d[i]=n+1;}return d;}
  public static string Report(string bound,string project){if(bound!=project)throw new UnauthorizedAccessException("unbound_default_deny");return "compliance:"+project+":not_regulatory_certification";}
 }
}
