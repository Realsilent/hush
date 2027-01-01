using System;
using System.IO;
using System.Threading.Tasks;
using Json=System.Collections.Generic.Dictionary<string,object>;
class SoundCheck{
 static int Main(){try{Run().GetAwaiter().GetResult();return 0;}catch(Exception e){Console.WriteLine(e.Message);return 1;}}
 static async Task Run(){
 System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
 var p=new Remote();p.Client.Id=File.ReadAllText("spotify.public").Trim();
 var d=await p.Client.Api("me/player");
 if(!d.ContainsKey("device")){Console.WriteLine("No active device");return;}
 var dev=(Json)d["device"];
 Console.WriteLine("Playing "+d["is_playing"]+" device "+dev["type"]+" level "+dev["volume_percent"]+" supports "+(dev.ContainsKey("supports_volume")?dev["supports_volume"]:"unspecified"));
 if(Environment.GetCommandLineArgs().Length==1||dev["volume_percent"]==null)return;
 int v=Convert.ToInt32(dev["volume_percent"]);if(v<2)return;
 await p.Sync();
 try{await p.Command("volume",Math.Max(0,v-6));for(int i=0;i<3;i++){await Task.Delay(900);await p.Sync();Console.WriteLine("read back "+p.Volume);var ds=await p.Client.Api("me/player/devices");foreach(Json x in (System.Collections.IEnumerable)ds["devices"])if((bool)x["is_active"])Console.WriteLine("device "+x["volume_percent"]);}}
 finally{p.Command("volume",v).GetAwaiter().GetResult();}
 await Task.Delay(3300);await p.Sync();Console.WriteLine("restored "+(p.Volume==v));
 }
}



