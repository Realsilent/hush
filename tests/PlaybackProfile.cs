using System;
using System.IO;
using System.Reflection;

using System.Windows;

using System.Windows.Media;

using System.Windows.Controls;

using System.Threading.Tasks;
using System.Diagnostics;
class PlaybackProfile{
static Window w; static object app;
static object Call(string name,params object[] args){return app.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(app,args);}
[STAThread]static void Main(string[] args){

 RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
 var a=new Application();var t=Assembly.LoadFrom("hush-desktop/hush.exe").GetType("App");app=Activator.CreateInstance(t);Call("Load",true);w=(Window)t.GetField("w",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(app);
 w.ContentRendered+=Run;a.Run(w);}

static object Field(string name){return app.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(app);}
static async void Run(object sender,EventArgs e){
 w.ContentRendered-=Run;
 string folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
 string file=Path.Combine(folder,"hush - Silence.wav");
 try{
 await Task.Delay(300);
 using(var b=new BinaryWriter(File.Create(file))){
 int len=44100*2*70;
 b.Write("RIFF".ToCharArray());b.Write(len+36);b.Write("WAVEfmt ".ToCharArray());
 b.Write(16);b.Write((short)1);b.Write((short)1);b.Write(44100);b.Write(88200);
 b.Write((short)2);b.Write((short)16);b.Write("data".ToCharArray());b.Write(len);b.Write(new byte[len]);
 }

 var local=Field("local");
 local.GetType().GetMethod("Start").Invoke(local,new object[]{file});
 await Task.Delay(1700);
 var panel=(Border)w.FindName("Player");
 var gradient=panel.Background;
 var frozen=gradient.CloneCurrentValue();frozen.Freeze();
 var solid=(Brush)w.Resources["Bg"];
 int passes=0;
 w.LayoutUpdated+=delegate{passes++;};
 using(var p=Process.GetCurrentProcess()){
 foreach(var brush in new[]{gradient,solid,frozen,frozen,solid,gradient}){
 panel.Background=brush;
 await Task.Delay(300);
 int initial=passes;
 p.Refresh();var user=p.UserProcessorTime;var kernel=p.PrivilegedProcessorTime;
 await Task.Delay(7000);
 p.Refresh();
 Console.WriteLine("{0}  user={1:F1}  kernel={2:F1}  layout={3}",brush==solid?"solid":brush==frozen?"frozen":"gradient",(p.UserProcessorTime-user).TotalMilliseconds,(p.PrivilegedProcessorTime-kernel).TotalMilliseconds,passes-initial);
 }
 }
 }finally{
 w.Close();File.Delete(file);Directory.Delete(folder);
 }
}
}


