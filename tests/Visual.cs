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
static bool startup;
static Window w;static string dir; static object app;
static object Call(string name,params object[] args){return app.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(app,args);}
static void Shot(string name){
 w.UpdateLayout();var v=(FrameworkElement)w.Content;
 var b=new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32);b.Render(v);
 var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using(var f=File.Create(dir+"/"+name+".png"))enc.Save(f);
}
[STAThread]static void Main(string[] args){
 startup=args.Contains("--startup");dir=args[0];Directory.CreateDirectory(dir);
 RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
 var a=new Application();var t=Assembly.LoadFrom(args.Length>1?args[1]:"hush-desktop/hush.exe").GetType("App");app=Activator.CreateInstance(t);Call("Load",true);w=(Window)t.GetField("w",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(app);
 w.ContentRendered+=Run;a.Run(w);}
static async void Run(object sender,EventArgs e){
 w.ContentRendered-=Run;
 Console.WriteLine("render "+(DateTime.Now-Process.GetCurrentProcess().StartTime).TotalMilliseconds);
 if(startup){w.Close();return;}
 await Task.Delay(250);
 foreach(int size in new[]{1120,720}){
 w.Width=size;w.Height=700; await Task.Delay(100);
 foreach(var s in "Local music|Favorites|Queue|History|Playlists|Spotify Connect|Liked songs|My playlists|Recently played|Search Spotify|Devices|Spotify queue|Settings".Split('|')){
 try{await (Task)Call("Show",s);}catch(Exception ex){((TextBlock)w.FindName("Status")).Text=ex.Message;}
 await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await Task.Delay(150);Shot(size+"-"+s);}
 long start=GC.GetTotalMemory(true);tlib(10000);await (Task)Call("Show","Local music");var rows=(ListBox)w.FindName("Rows");w.UpdateLayout();Console.WriteLine("index retained KiB="+(GC.GetTotalMemory(true)-start)/1024);Shot(size+"-tracks");
 for(int run=0;run<3;run++){var sw=Stopwatch.StartNew();for(int i=0;i<200;i++){rows.ScrollIntoView(rows.Items[i*45]);w.UpdateLayout();}Console.WriteLine(size+" scroll "+sw.ElapsedMilliseconds);}
 tlib(0);}
 ((Button)w.FindName("Mini")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);Shot("mini");w.Close();}
 static void tlib(int n){app.GetType().GetField("library",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(app,Enumerable.Range(0,n).Select(i=>@"C:\Audio\Artist - Track "+i+".wav").ToArray());}
}
