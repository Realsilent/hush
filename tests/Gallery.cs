using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
// Capture the real isolated player. No account, stored preferences or network access.
class Gallery {
static Window w;static string dir; static object app;
static object Call(string name,params object[] args){return app.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(app,args);}
static void Shot(string name){
 w.UpdateLayout();var v=(FrameworkElement)w.Content;
 var b=new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32);b.Render(v);
 var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using(var f=File.Create(dir+"/"+name+".png"))enc.Save(f);
}
[STAThread]static void Main(string[] args){
 dir=args[0];Directory.CreateDirectory(dir);
 RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
 var a=new Application();var t=Assembly.LoadFrom("hush-desktop/hush.exe").GetType("App");app=Activator.CreateInstance(t);Call("Load",true);w=(Window)t.GetField("w",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(app);
 w.ContentRendered+=Run;a.Run(w);}

static async void Run(object sender,EventArgs e){
 w.ContentRendered-=Run;
 var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
 var files=new System.Collections.Generic.List<string>();
 try{
    string[] tracks={
        "Glass Hour|Lena Rowe - Narrow Light","Soft Focus|Low Atlas - Night Drive",
        "Tidal Maps|Mira Vale - Driftwood","Northbound|Isla West - Still Water",
        "Second Floor|Oren Gray - Courtyard","Glass Hour|Lena Rowe - Slow Motion",
        "Halftone|Sable Key - Morning Paper","Field Notes|Noel Bay - Last Train",
        "Soft Focus|Low Atlas - After Rain","Tidal Maps|Mira Vale - Low Tide",
        "Halftone|Sable Key - The Crossing","Field Notes|Noel Bay - Platform Six"};
    foreach(var track in tracks){
        var parts=track.Split('|');
        var file=Path.Combine(Directory.CreateDirectory(Path.Combine(root,parts[0])).FullName,parts[1]+".wav");
        files.Add(file);
        using(var b=new BinaryWriter(File.Create(file))){
            int len=8000*2*(168+files.Count*11);
            b.Write("RIFF".ToCharArray());b.Write(len+36);b.Write("WAVEfmt ".ToCharArray());
            b.Write(16);b.Write((short)1);b.Write((short)1);b.Write(8000);b.Write(16000);
            b.Write((short)2);b.Write((short)16);b.Write("data".ToCharArray());b.Write(len);
            b.BaseStream.SetLength(44+len);
        }
    }
    app.GetType().GetField("library",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(app,files.ToArray());
    await (Task)Call("Show","Local music");
    var rows=(ListBox)w.FindName("Rows");
    await (Task)Call("Activate",rows.Items[2]);
    await Task.Delay(1100);
    ((Slider)w.FindName("Seek")).Value=78;
    await Task.Delay(850);
    Shot("library");
    w.Width=780;await Task.Delay(400);Shot("narrow");
    ((Button)w.FindName("SearchLink")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    ((TextBox)w.FindName("Query")).Text="Mira Vale";await Task.Delay(800);Shot("search");
    Call("HideSearch");
    ((Button)w.FindName("Mini")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    await Task.Delay(300);Shot("mini");
 }catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
 finally{
    w.Close();
    foreach(var file in files)File.Delete(file);
    foreach(var album in Directory.GetDirectories(root))Directory.Delete(album);
    Directory.Delete(root);
 }
}
}
