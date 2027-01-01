// Explicit live test. Plays a saved track briefly on this test instance only.
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using System.Linq;
class BuiltInTest{
 const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
 static object app;
 static bool requireClosed;
 static object Field(string name){return app.GetType().GetField(name,Private).GetValue(app);}
 static Task Call(string name,params object[] args){return (Task)app.GetType().GetMethod(name,Private).Invoke(app,args);}
 static object Value(object target,string name){return target.GetType().GetProperty(name).GetValue(target);}
 static bool Audible(){return Field("host")!=null&&(bool)Value(Field("host"),"Audible");}
 static void ExternalWindows(){
    foreach(var name in new[]{"Spotify","chrome","brave","firefox","msedge","opera","vivaldi"}){
        int count=Process.GetProcessesByName(name).Count(p=>p.MainWindowHandle!=IntPtr.Zero&&!string.IsNullOrEmpty(p.MainWindowTitle));
        if(count>0)Console.WriteLine(name+" external windows="+count);
        if(count>0&&requireClosed)throw new Exception("Close browser and Spotify windows for this test.");
        if(name=="Spotify"&&Process.GetProcessesByName(name).Length>0)throw new Exception("Close Spotify before this test.");
    }
 }
 [STAThread] static int Main(string[] args){
    if(args.Length<2||args[1]!="--play")return 2;
    requireClosed=args.Contains("--closed");
    System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
    var runtime=new Application();
    var t=Assembly.LoadFrom(Path.GetFullPath(args[0])).GetType("App");
    app=Activator.CreateInstance(t);
    t.GetMethod("Load",Private).Invoke(app,new object[]{true});
    var w=(Window)Field("w");
    w.ContentRendered+=async delegate{
        var remote=Field("spotify");
        var sync=remote.GetType().GetMethod("Sync");
        bool stop=false;
        try{
            ExternalWindows();
            t.GetField("connected",Private).SetValue(app,true);
            await Call("Show","Spotify Connect");
            if(remote.GetType().GetField("Device").GetValue(remote)!=null)throw new Exception("Existing playback device. Test skipped.");
            var rows=(ListBox)w.FindName("Rows");
            if(rows.Items.Count==0)throw new Exception("No saved tracks found.");
            if(Field("host")!=null)throw new Exception("Unexpected playback host during browsing.");
            Console.WriteLine("No playback host while browsing. Activating saved track.");
            await Call("Activate",rows.Items[0]);
            var host=Field("host");
            if(host==null)throw new Exception("Could not start built-in device. "+((TextBlock)w.FindName("Status")).Text);
            stop=true;
            for(int i=0;i<24&&!Audible();i++)await Task.Delay(750);
            if(!Audible())throw new Exception("No audio detected. "+((TextBlock)w.FindName("Status")).Text);
            await Task.Delay(1100);
            await (Task)sync.Invoke(remote,null);
            ExternalWindows();
            if(!Equals(Value(host,"Id"),remote.GetType().GetField("DeviceId").GetValue(remote))||
                !(bool)Value(remote,"Playing")||(double)Value(remote,"Position")<=0)throw new Exception("Playback did not advance on hush.");
            Console.WriteLine("PASS Windows audio active, playback advancing on the built-in device.");
            await Call("Dispatch","seek",10,remote,-1,0);
            await Task.Delay(1500);
            await (Task)sync.Invoke(remote,null);
            if((double)Value(remote,"Position")<9.5)throw new Exception("Seek failed.");
            Console.WriteLine("PASS seek");
            w.WindowState=WindowState.Minimized;
            await Task.Delay(1400);
            if(!Audible())throw new Exception("No audio while minimized.");
            w.WindowState=WindowState.Normal;
            Console.WriteLine("PASS playback while minimized");
            await Call("Dispatch","pause",0,remote,-1,0);
            await Task.Delay(1700);
            await (Task)sync.Invoke(remote,null);
            if(Audible()||(bool)Value(remote,"Playing"))throw new Exception("Pause failed.");
            stop=false;
            Console.WriteLine("PASS pause");
            ExternalWindows();
        }catch(Exception ex){Console.WriteLine(ex.GetBaseException().Message);Environment.ExitCode=1;}
        if(stop&&Field("host")!=null&&Equals(Value(Field("host"),"Id"),remote.GetType().GetField("DeviceId").GetValue(remote)))
            try{await Call("Dispatch","pause",0,remote,-1,0);}catch{}
        w.Close();
    };
    runtime.Run(w);return Environment.ExitCode;
 }
}
