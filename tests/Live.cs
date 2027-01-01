using System;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
using Json=System.Collections.Generic.Dictionary<string,object>;
class Live {
 static int Main(string[] args){
 try{Run(args).GetAwaiter().GetResult();return 0;}catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
 }
 static async Task Run(string[] args){
 System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
 var r=new Remote();r.Client.Id=File.ReadAllText("spotify.public").Trim();
 // Only the desktop app owns the OAuth callback. Test the saved session here.
 foreach(var path in new[]{"me/tracks?limit=10","me/playlists?limit=10","me/player/devices","me/player/queue","me/player/recently-played?limit=10"}){
 try{
 var d=await r.Client.Api(path);
 var values=d.Values.OfType<System.Collections.IList>().FirstOrDefault();
 if(args.Contains("activate")&&path.EndsWith("devices")&&values!=null&&values.Count==1){var device=(Json)values[0]; if(!(bool)device["is_active"]&&!(bool)device["is_restricted"]&&device["type"].ToString()=="Computer"){await r.Client.Api("me/player","PUT",new{device_ids=new[]{device["id"]},play=false});Console.WriteLine("Transfer accepted");await Task.Delay(1500);}} if(path.EndsWith("devices")&&values!=null)foreach(var dev in values.OfType<Json>())Console.WriteLine("type="+dev["type"]+" active="+dev["is_active"]+" restricted="+dev["is_restricted"]); Console.WriteLine(path+" "+(values==null?"":values.GetType().Name)+" count="+(values==null?"none":values.Count.ToString()));
 }catch(Exception e){Console.WriteLine(e.Message);if(e.Message.Contains("sign in"))throw;}
 }
 await r.Sync();
 Console.WriteLine("activeDevice="+(r.Device!=null)+" playing="+r.Playing+" item="+(r.Link!=null)+" position="+r.Position);
 if(args.Contains("transport")&&r.Link!=null){
 bool playing=r.Playing; string link=r.Link;
 try{await r.Command(playing?"pause":"play");await Task.Delay(1350);await r.Sync();Console.WriteLine("toggled="+(r.Playing!=playing));}
 finally{r.Command(playing?"play":"pause").GetAwaiter().GetResult();}
 await Task.Delay(1100);await r.Sync();Console.WriteLine("restored="+(r.Playing==playing&&link==r.Link));
 }
 }
}






