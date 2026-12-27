using System;
using System.Collections.Generic;
namespace DeskBox.Engineering { public static class ToolboxService {
 public static double Scale(double v,double inMin,double inMax,double outMin,double outMax){ if(inMax==inMin) throw new ArgumentException("range"); return outMin+(v-inMin)*(outMax-outMin)/(inMax-inMin); }
 public static ushort Crc16(byte[] data){ ushort crc=0xFFFF; foreach(byte b in data){ crc^=b; for(int i=0;i<8;i++) crc=(crc&1)!=0?(ushort)((crc>>1)^0xA001):(ushort)(crc>>1);} return crc; }
 public static string Use(bool bound,string tool){ if(!bound) throw new UnauthorizedAccessException("unbound_default_deny"); return "readonly:"+tool; }
}}
