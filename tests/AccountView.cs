using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
class VisualTest{
static Window w;static string dir; static object app;
static object Call(string name,params object[] args){return app.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(app,args);}
static void Shot(string name){
 w.UpdateLayout();var v=(FrameworkElement)w.Content;
 var b=new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32);b.Render(v);
 var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using(var f=File.Create(dir+"/"+name+".png"))enc.Save(f);
}
[STAThread]static void Main(string[] args){
 dir=".tools/account-check";Directory.CreateDirectory(dir);System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
 RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
 var a=new Application();var t=Assembly.LoadFrom("hush-desktop/hush.exe").GetType("App");app=Activator.CreateInstance(t);Call("Load",true);w=(Window)t.GetField("w",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(app);
 w.ContentRendered+=Run;a.Run(w);}
static async void Run(object sender,EventArgs e){
 w.ContentRendered-=Run;
 try{
 await Task.Delay(500);
 app.GetType().GetField("connected",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(app,true);
 foreach(string title in new[]{"Spotify Connect","Devices","My playlists","Recently played","Spotify queue"}){
 var timer=Stopwatch.StartNew();
 await (Task)Call("Show",title);
 Console.WriteLine(title+" first="+timer.ElapsedMilliseconds);
 if(title=="My playlists"){
 timer.Restart();await (Task)Call("Show",title);Console.WriteLine("cached playlists ms="+timer.ElapsedMilliseconds);
 }
 Call("Refresh");
 if(title=="Spotify Connect"){
 var songs=(ListBox)w.FindName("Rows");
 if(songs.Items.Count==0)throw new Exception(((TextBlock)w.FindName("Status")).Text);
 if(Environment.GetCommandLineArgs().Contains("--all")){
 int count=0;
 while(count<songs.Items.Count){
 count=songs.Items.Count;songs.ScrollIntoView(songs.Items[count-1]);w.UpdateLayout();
 for(int i=0;i<100&&songs.Items.Count==count;i++){await Task.Delay(100);if(!(bool)app.GetType().GetField("fetching",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(app)&&i>5)break;}
 }
 Console.WriteLine("continuous rows="+songs.Items.Count);
 Shot("end");songs.ScrollIntoView(songs.Items[0]);w.UpdateLayout();
 if(songs.Items.Count!=Convert.ToInt32(((TextBlock)w.FindName("Summary")).Text.Split(' ')[0]))throw new Exception("Missing songs");
 }
 }
 foreach(int width in new[]{1120,900,720}){
 w.Width=width;w.Height=width==900?600:740;await Task.Delay(200);w.UpdateLayout();
 Shot(title+"-"+width);if(title=="Spotify Connect"){await Task.Delay(1200);Shot("liked-"+width);Console.WriteLine("art="+(((Image)w.FindName("Art")).Source!=null));}var list=(ListBox)w.FindName("Rows");
 var track=(TextBlock)w.FindName("Track");
 var slider=(Slider)w.FindName("Seek");
 Console.WriteLine(title+" width="+width+" rows="+list.Items.Count+" trackVisible="+(track.ActualHeight>0)+" duration="+(slider.Maximum>1)+" seekHeight="+slider.ActualHeight);
 }
 }
 await (Task)Call("Show","My playlists");
 var playlists=(ListBox)w.FindName("Rows");
 if(playlists.Items.Count>0){
 var entry=playlists.Items[0];
 if((string)entry.GetType().GetField("Performer").GetValue(entry)!="playlist")throw new Exception("Expected playlist");var open=(Func<Task>)entry.GetType().GetField("Open").GetValue(entry);
 await open();
 Console.WriteLine("playlist contents="+playlists.Items.Count+" status="+((TextBlock)w.FindName("Status")).Text);
 foreach(int width in new[]{1120,900,720}){w.Width=width;w.Height=width==900?600:740;await Task.Delay(350);Shot("playlist-"+width);}
 }
 await (Task)Call("Show","Settings");w.Width=900;w.Height=600;await Task.Delay(300);Shot("settings-900");
 var search=(TextBox)w.FindName("Query");
 Call("FocusSearch");await Task.Delay(150);Shot("search-dialog");Call("HideSearch");
 search.Text="jazz"; await Task.Delay(6000);
 var results=(ListBox)w.FindName("Rows");
 if(results.Items.Count==0)throw new Exception("Search failed "+((TextBlock)w.FindName("Status")).Text);
 Console.WriteLine("search count="+results.Items.Count);
 foreach(int width in new[]{720,1120}){w.Width=width;w.Height=width==900?600:740;await Task.Delay(250);Shot("search-"+width);}
 search.Clear();await Task.Delay(400);
 if(((TextBlock)w.FindName("Heading")).Text!="Settings")throw new Exception("Search return");
 foreach(int width in new[]{1120,900,720}){
 w.Width=width;w.Height=width==900?600:740;Call("ToggleLyrics");await Task.Delay(400);Shot("stream-lyrics-"+width);Call("CloseLyrics");
 }
 Call("ToggleMini");await Task.Delay(350);Shot("compact");Call("ToggleMini");
 }catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace);Environment.ExitCode=1;}
 finally{w.Close();}
}
}





