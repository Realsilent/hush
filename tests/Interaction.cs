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
class PlayerApi:System.Net.Http.HttpMessageHandler {
 public int requests,searches;
 public TaskCompletionSource<System.Net.Http.HttpResponseMessage> deviceRead,playerRead;
 public bool limited,nearEnd;
 public bool incomplete,noDevice,discovered;
 public TaskCompletionSource<System.Net.Http.HttpResponseMessage> delayed=new TaskCompletionSource<System.Net.Http.HttpResponseMessage>();
 public string last,body,method;
 public bool mutedDevice,disconnected;
 protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,System.Threading.CancellationToken token){
    var reply=new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK);
    string json="{}";
    if(request.Method==System.Net.Http.HttpMethod.Get){
        json="{\"device\":{\"name\":\"Test output\",\"id\":\"desk\",\"volume_percent\":65,\"is_restricted\":false,\"supports_volume\":"+(mutedDevice?"false":"true")+"},\"is_playing\":false,\"item\":null}";
        var path=request.RequestUri.AbsolutePath;
        if(path.EndsWith("/me/player")&&playerRead!=null)return playerRead.Task;
        if(path.EndsWith("/me/player")&&nearEnd)
            json=json.Replace("\"is_playing\":false,\"item\":null","\"is_playing\":true,\"progress_ms\":27000,\"item\":{\"name\":\"Ending\",\"duration_ms\":30000}");
        if(path.EndsWith("/me/player")&&noDevice)json="{}";
        if(path.EndsWith("/devices")&&deviceRead!=null)return deviceRead.Task;
        if(path.EndsWith("/devices"))json=discovered?"{\"devices\":[{\"type\":\"Computer\",\"name\":\"Desk\",\"id\":\"desk\",\"is_restricted\":false,\"is_active\":false}]}":"{\"devices\":[]}";
        if(path.EndsWith("/search")){searches++;return delayed.Task.ContinueWith(t=>new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new System.Net.Http.StringContent("{}")});}
        if(path.EndsWith("/me/tracks"))json="{\"items\":[{\"type\":\"track\",\"name\":\"Third\",\"uri\":\"spotify:track:third\"},{\"type\":\"track\",\"name\":\"First\",\"uri\":\"spotify:track:first\"}],\"next\":null,\"total\":2}";
        if(path.EndsWith("/me/tracks")&&incomplete)json="{}";
        if(path.EndsWith("/me/tracks")&&limited){
            reply.StatusCode=(System.Net.HttpStatusCode)429;
            reply.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
        }
        if(path.EndsWith("/me/playlists"))json="{\"items\":[{\"name\":\"Test\",\"id\":\"abc\"}]}";
        if(path.EndsWith("/me/library/contains"))json="[false]";
    }else{
        if(disconnected)reply.StatusCode=System.Net.HttpStatusCode.NotFound;
        requests++;method=request.Method.Method;last=request.RequestUri.PathAndQuery;
        body=request.Content==null?"":request.Content.ReadAsStringAsync().Result;
    }
    reply.Content=new System.Net.Http.StringContent(json);return Task.FromResult(reply);
 }
}
class VisualTest{
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool PrintWindow(IntPtr hwnd,IntPtr hdc,uint flags);
 static void CaptionShot(){
    var dpi=PresentationSource.FromVisual(w).CompositionTarget.TransformToDevice;
    using(var bmp=new System.Drawing.Bitmap((int)(w.ActualWidth*dpi.M11),Math.Max(48,(int)(48*dpi.M22)))){
        using(var graphics=System.Drawing.Graphics.FromImage(bmp)){
            var hdc=graphics.GetHdc();
            try{if(!PrintWindow(new System.Windows.Interop.WindowInteropHelper(w).Handle,hdc,2))return;}
            finally{graphics.ReleaseHdc(hdc);}
        }
        bmp.Save(Path.Combine(dir,"restored-caption.png"),System.Drawing.Imaging.ImageFormat.Png);
        if(!SystemParameters.HighContrast)Check(bmp.GetPixel(bmp.Width/2,(int)(21*dpi.M22)).GetBrightness()<.4,"dark caption after mini and minimize restore");
    }
 }
static Window w;static string dir; static object app;
static object Call(string name,params object[] args){return app.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(app,args);}
static void Shot(string name){PopupShot((FrameworkElement)w.Content,name);}
static void PopupShot(FrameworkElement v,string name){
 w.UpdateLayout();v.UpdateLayout();
 var b=new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32);b.Render(v);
 var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using(var f=File.Create(dir+"/"+name+".png"))enc.Save(f);
}
[STAThread]static void Main(string[] args){
 dir=args[0];Directory.CreateDirectory(dir);
 RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
 var a=new Application();var t=Assembly.LoadFrom("hush-desktop/hush.exe").GetType("App");app=Activator.CreateInstance(t);Call("Load",true);w=(Window)t.GetField("w",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(app);
 w.ContentRendered+=Run;a.Run(w);}

static void KeyPress(UIElement target,Key key){
 var args=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),Environment.TickCount,key);
 args.RoutedEvent=Keyboard.PreviewKeyDownEvent;target.RaiseEvent(args);
}
static void Click(string button){((Button)w.FindName(button)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
static object Field(string name){return app.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(app);}
static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("pass "+label);}
static async void Run(object sender,EventArgs e){
 w.ContentRendered-=Run;
 string folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
 string second=Path.Combine(folder,"hush - Second.wav"),nextLyrics=Path.ChangeExtension(second,".lrc");
 string file=Path.Combine(folder,"hush - Silence.wav"),lrc=Path.ChangeExtension(file,".lrc");
 try{
 await Task.Delay(300);
 using(var b=new BinaryWriter(File.Create(file))){
 int len=44100*2*30;
 b.Write("RIFF".ToCharArray());b.Write(len+36);b.Write("WAVEfmt ".ToCharArray());
 b.Write(16);b.Write((short)1);b.Write((short)1);b.Write(44100);b.Write(88200);
 b.Write((short)2);b.Write((short)16);b.Write("data".ToCharArray());b.Write(len);b.Write(new byte[len]);
 }
 var recovery=Activator.CreateInstance(app.GetType());
 var flags=BindingFlags.Instance|BindingFlags.NonPublic;
 string settings=Path.Combine(folder,"settings.json");
 var restore=app.GetType().GetMethod("Restore",flags);
 var save=app.GetType().GetMethod("WriteSettings",flags);
 app.GetType().GetField("path",flags).SetValue(recovery,settings);
 var marker=app.GetType().GetMethod("SessionMarker",flags);
 Func<bool,bool> mark=running=>(bool)marker.Invoke(recovery,new object[]{running});
 Check(!mark(true)&&mark(true),"an interrupted session is detected on restart");
 mark(false);
 Check(!mark(true),"clean shutdown clears the interrupted session indicator");
 File.Delete(Path.Combine(folder,"session.state"));
 File.WriteAllText(settings+".bak","{\"Volume\":37}");
 var good=restore.Invoke(recovery,null);
 Check((int)good.GetType().GetField("Volume").GetValue(good)==37,"missing settings recover from backup");
 File.WriteAllText(settings,"broken");
 app.GetType().GetField("data",flags).SetValue(recovery,restore.Invoke(recovery,null));
 save.Invoke(recovery,null);
 Check(File.ReadAllText(settings+".bak").Contains("37")&&File.ReadAllText(settings).Contains("37")&&Directory.GetFiles(folder,"*.damaged-*").Length==1,"recovery preserves both original files");
 File.WriteAllText(settings+".bak","bad");
 File.WriteAllText(settings,"invalid");
 restore.Invoke(recovery,null);save.Invoke(recovery,null);
 Check(File.ReadAllText(settings)=="invalid"&&File.ReadAllText(settings+".bak")=="bad","unreadable settings stay untouched");
 foreach(string temp in Directory.GetFiles(folder,"settings.json*"))File.Delete(temp);
 File.Copy(file,second);
 File.WriteAllText(nextLyrics,"[00:00.00]Start\n[00:10.00]Next");
 File.WriteAllLines(lrc,Enumerable.Range(0,30).Select(i=>"[00:"+i.ToString("00")+"]Line "+(i+1)));
 app.GetType().GetField("library",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(app,new[]{file});
 await (Task)Call("Show","Local music");w.UpdateLayout();
 var rows=(ListBox)w.FindName("Rows");
 var brandShape=(System.Windows.Shapes.Path)w.FindName("BrandMark");
 var rest=brandShape.Data;
 Call("AnimateQuiet");
 await Task.Delay(145);
 if(SystemParameters.ClientAreaAnimation)Check(brandShape.Data!=rest&&brandShape.Data.Bounds.Width>250,"waveform animates once");
 await Task.Delay(1650);
 Check(brandShape.Data==rest&&rest.IsFrozen,"logo returns to the static mark");
 var searchButton=(Button)w.FindName("SearchLink");
 var originalSize=searchButton.RenderSize;
 searchButton.Focus();w.UpdateLayout();
 Check(searchButton.IsKeyboardFocused&&searchButton.RenderSize==originalSize,"keyboard focus preserves button dimensions");
 Click("SearchLink");
 var input=(TextBox)w.FindName("Query");w.UpdateLayout();
 Check(input.IsKeyboardFocused,"search receives focus");
 KeyPress(input,Key.L);Check(!(bool)Field("lyricsOpen"),"typing preserves search");
 input.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
 Check(((Grid)w.FindName("SearchLayer")).IsKeyboardFocusWithin,"Tab stays in search dialog");
 KeyPress(input,Key.Escape);Check(!input.IsVisible&&searchButton.IsKeyboardFocused,"Escape restores focus");
 var box=(ListBoxItem)rows.ItemContainerGenerator.ContainerFromIndex(0);
 foreach(var evt in new[]{UIElement.PreviewMouseLeftButtonDownEvent,UIElement.PreviewMouseLeftButtonUpEvent}){
 var me=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount,System.Windows.Input.MouseButton.Left){RoutedEvent=evt,Source=box};
 rows.RaiseEvent(me);
 }
 await Task.Delay(1500);
 var local=Field("local");
 var audio=(MediaPlayer)local.GetType().GetField("Audio").GetValue(local);
 Check(audio.Position.TotalSeconds>0,"single click starts local playback");
 Call("SongMenu",rows.Items[0]);await Task.Delay(120);
 var localMenu=(ContextMenu)Field("songMenu");
 Check(localMenu.IsOpen&&localMenu.Items.OfType<MenuItem>().Any(x=>x.Header.ToString()=="Show in folder"),"local file context menu");
 PopupShot(localMenu,"local-actions");localMenu.IsOpen=false;
 Click("More");await Task.Delay(120);
 var moreMenu=((Button)w.FindName("More")).ContextMenu;
 PopupShot(moreMenu,"more-actions");moreMenu.IsOpen=false;
 var playControl=(Button)w.FindName("Play");
 playControl.Focus();w.UpdateLayout();
 var circle=(Border)playControl.Template.FindName("PlayCircle",playControl);
 Check(circle.BorderBrush==w.Resources["Accent"],"play has a visible keyboard focus ring");
 Check(((Slider)w.FindName("Seek")).Maximum>=29&&((Slider)w.FindName("Seek")).Value>0,"duration and position update after media opens");
 Call("Tint",0xff0000u);Call("Tint",0x0000ffu);
 await Task.Delay(750);
 var fill=((Border)w.FindName("Player")).Background as ImageBrush;
 Check(fill!=null&&fill.IsFrozen&&object.ReferenceEquals(fill,((DockPanel)w.FindName("LyricsPage")).Background),"share final cached player gradient");
 var px=new byte[4];((BitmapSource)fill.ImageSource).CopyPixels(new Int32Rect(0,511,1,1),px,4,0);
 Check(px[0]>px[2]&&px[0]>px[1],"latest tint wins fast changes");
 var vol=(Slider)w.FindName("Volume");
 vol.Value=72;vol.Value=42;Call("Refresh");
 Check(Math.Abs(audio.Volume-.42)<.001,"slider output");
 Click("Mute");Check(audio.Volume==0,"mute");Click("Mute");Check(Math.Abs(audio.Volume-.42)<.001,"restore");
 Click("Play");await Task.Delay(350);
 var seek=(Slider)w.FindName("Seek");seek.Value=5;seek.Value=9;Call("Refresh");await Task.Delay(550);
 Check(Math.Abs(audio.Position.TotalSeconds-9)<.25,"pause and seek");
 Click("Lyrics");await Task.Delay(650);
 var verses=(StackPanel)w.FindName("Verses");
 Check(verses.Children.Count==30&&(int)Field("activeLine")==9,"timed lyrics");
 foreach(int width in new[]{1120,720}){w.Width=width;await Task.Delay(250);Shot("lyrics-"+width);}
 ((Button)verses.Children[13]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 await Task.Delay(450);Check((int)Field("activeLine")==13,"lyric jump");
 Call("PauseFollow");
 var scroll=(ScrollViewer)w.FindName("VerseScroll");scroll.ScrollToTop();
 audio.Position=TimeSpan.FromSeconds(16);Call("Refresh");await Task.Delay(250);
 Check(scroll.VerticalOffset<2,"manual scroll holds");
 await Task.Delay(3200);Check(scroll.VerticalOffset>250,"auto-follow resumes after three seconds");
 audio.Position=TimeSpan.FromSeconds(13);Call("Refresh");
 Click("BackLyrics");Check(rows.Items.Count==1&&rows.IsVisible,"return to list");
 Click("Mini");await Task.Delay(250);Check(w.Topmost&&w.Width<600,"mini mode");Shot("mini-local");
 Click("Mini");Check(w.Width==720&&!w.Topmost,"restore size");
 w.WindowState=WindowState.Minimized;await Task.Delay(180);
 w.WindowState=WindowState.Normal;w.Activate();await Task.Delay(150);
 CaptionShot();
 Click("Play");await Task.Delay(1250);Check(audio.Position.TotalSeconds>13.5,"resume");
 Click("Play");
 var data=Field("data");
 var queue=(System.Collections.Generic.List<string>)data.GetType().GetField("Queue").GetValue(data);
 queue.Add(second);
 Click("Lyrics");await Task.Delay(350);
 Click("Next");await Task.Delay(700);
 Call("LocalEnded",audio,EventArgs.Empty);
 Call("LocalFailed",audio,null);
 var currentAudio=(MediaPlayer)local.GetType().GetField("Audio").GetValue(local);
 Check(currentAudio.Source.LocalPath==second&&currentAudio.Position.TotalSeconds>0&&Math.Abs(currentAudio.Volume-.42)<.001,"skip ignores old decoder events and retains volume");
 Check(verses.Children.Count==2&&(int)Field("activeLine")==0,"skip reloads timed lyrics");
 Click("Prev");await Task.Delay(700);
 Check(verses.Children.Count==30&&(int)Field("activeLine")==0,"previous restores timed lyrics");
 Click("Play");Click("BackLyrics");
 var trackView=app.GetType().Assembly.GetType("TrackView");
 var storeCover=trackView.GetMethod("StoreCover",BindingFlags.NonPublic|BindingFlags.Static);
 var lookup=trackView.GetMethod("TryCover",BindingFlags.NonPublic|BindingFlags.Static);
 for(int i=0;i<80;i++)storeCover.Invoke(null,new object[]{"test"+i,null});
 lookup.Invoke(null,new object[]{"test0",null});
 storeCover.Invoke(null,new object[]{"test80",null});
 var covers=(System.Collections.IDictionary)trackView.GetField("covers",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
 Check(covers.Count==80&&covers.Contains("test0")&&!covers.Contains("test1")&&covers.Contains("test80"),"bounded artwork cache retains recently used covers");
 var remote=Field("spotify");
 var client=remote.GetType().GetField("Client");
 var api=new PlayerApi();
 var fake=Activator.CreateInstance(client.FieldType,BindingFlags.NonPublic|BindingFlags.Instance,null,new object[]{api},null);
 client.SetValue(remote,fake);
 app.GetType().GetField("connected",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(app,true);
 await (Task)Call("Show","Spotify Connect");Call("Refresh");
 Check(Field("player")==local&&Math.Abs(vol.Value-42)<.1,"Spotify browsing retains paused local track and volume");
 var switchPlayer=((Button)w.FindName("More")).ContextMenu.Items.OfType<MenuItem>().Single(x=>x.Header.ToString()=="Use Spotify player");
 switchPlayer.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Task.Delay(150);
 Call("ToggleLyrics");
 Check(!(bool)Field("lyricsOpen")&&!((Button)w.FindName("Lyrics")).IsVisible,"Spotify has no lyrics handoff");
 Check(Field("player")==remote&&vol.Value==65,"explicit Spotify switch selects device volume");
 app.GetType().GetField("player",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(app,remote);
 app.GetType().GetField("busy",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(app,true);
 var sync=remote.GetType().GetMethod("Sync");
 api.nearEnd=true;
 await (Task)Call("SyncPlayback");
 var delay=((DateTime)Field("sync")-DateTime.UtcNow).TotalSeconds;
 Check(delay>3&&delay<=3.5,"schedule device refresh just after the song ends");
 api.nearEnd=false;
 await (Task)Call("SyncPlayback");Call("Refresh");
 Check(((DateTime)Field("sync")-DateTime.UtcNow).TotalSeconds>14,"restore normal polling when paused");
 Check(vol.IsEnabled&&vol.Value==65,"Connect volume read");
 api.playerRead=new TaskCompletionSource<System.Net.Http.HttpResponseMessage>();
 var earlier=(Task)sync.Invoke(remote,null);
 Check(!earlier.IsCompleted,"player request is pending before volume change");
 vol.Value=55;vol.Value=41;vol.Value=28;Call("Refresh");await Task.Delay(450);
 api.playerRead.SetException(new System.Net.Http.HttpRequestException("late player error"));
 await earlier;
 api.playerRead=null;
 Check(vol.Value==28,"late player error cannot overwrite the volume command");
 Check(api.requests==1&&api.last=="/v1/me/player/volume?volume_percent=28&device_id=desk","remote coalescing and explicit device while browsing");
 await (Task)sync.Invoke(remote,null);Call("Refresh");
 Check(vol.Value==28,"ignore stale device read");
 Click("Mute");await Task.Delay(300);Check(api.last.Contains("volume_percent=0&"),"remote mute");
 Click("Mute");await Task.Delay(300);Check(api.last.Contains("volume_percent=28&"),"remote restore");
 Click("Play");await Task.Delay(100);Check(api.last.Contains("player/play?"),"remote play");
 Click("Play");await Task.Delay(100);Check(api.last.Contains("player/pause?"),"remote pause");
 Click("Next");await Task.Delay(100);Check(api.last.Contains("player/next?"),"remote next");
 Click("Prev");await Task.Delay(100);Check(api.last.Contains("player/previous?"),"remote previous");
 var songs=new System.Collections.Generic.List<System.Collections.Generic.Dictionary<string,object>>();
 foreach(string id in new[]{"first","second","third"})songs.Add(new System.Collections.Generic.Dictionary<string,object>{{"type","track"},{"uri","spotify:track:"+id},{"name",id}});
 await (Task)Call("Show","Search Spotify");Call("Display",songs);await (Task)Call("Activate",rows.Items[1]);
 Check(api.body.Contains("spotify:track:first")&&api.body.Contains("spotify:track:third")&&api.body.Contains("\"position\":1"),"play page from clicked track");
 Click("ShuffleMode");await Task.Delay(150);Check(api.last.Contains("shuffle?state=true"),"shuffle");
 Click("RepeatMode");await Task.Delay(150);Check(api.last.Contains("repeat?state=context"),"repeat");
 Call("SetSleep",15);
 var timer=(DispatcherTimer)Field("sleep");timer.Interval=TimeSpan.FromMilliseconds(60);
 await Task.Delay(300);Check(!timer.IsEnabled&&api.last.Contains("/pause"),"sleep timer pauses once");
 Call("SongMenu",rows.Items[0]);await Task.Delay(120);
 var menu=(ContextMenu)Field("songMenu");
 PopupShot(menu,"remote-actions");
 Check((string)((MenuItem)menu.Items[2]).Header=="Like","saved state check");
 ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
 await Task.Delay(100);Check(api.method=="POST"&&api.last.Contains("/queue?uri="),"queue song");
 ((MenuItem)menu.Items[2]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
 await Task.Delay(100);Check(api.method=="PUT"&&api.last.Contains("/me/library?uris="),"save song");
 var playlists=(MenuItem)menu.Items[1];
 await (Task)Call("PopulateLists",playlists,"spotify:track:first",0,0);
 ((MenuItem)playlists.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
 await Task.Delay(100);Check(api.method=="POST"&&api.last.Contains("/playlists/abc/items")&&api.body.Contains("spotify:track:first"),"add song to playlist");
 menu.IsOpen=false;
 app.GetType().GetField("connected",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(app,true);
 await (Task)Call("Show","Spotify Connect");w.UpdateLayout();
 Call("ToggleFilter");Click("SortLoaded");Check(rows.Items[0].ToString().StartsWith("First"),"sort loaded songs");
 await (Task)Call("Activate",rows.Items[0]);
 Check(api.body.Contains("\"position\":0")&&api.body.IndexOf(":first")<api.body.IndexOf(":third"),"queue follows sort order");
 ((TextBox)w.FindName("FilterLoaded")).Text="Third";Check(rows.Items.Count==1,"filter loaded songs");
 await (Task)Call("Activate",rows.Items[0]);
 Check(api.body.Contains(":third")&&!api.body.Contains(":first"),"queue excludes filtered tracks");
 Call("ToggleFilter");Check(rows.Items.Count==2,"clear loaded filter");
 Call("Display",songs);
 await (Task)Call("Activate",rows.Items[1]);
 Check(api.body.Contains(":second")&&api.body.Contains(":third"),"queue continues into appended results");
 Call("SongMenu",rows.Items[0]);await Task.Delay(120);
 menu=(ContextMenu)Field("songMenu");
 ((MenuItem)menu.Items[2]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
 await Task.Delay(150);menu.IsOpen=false;
 Check(api.method=="DELETE"&&api.last.Contains("/me/library?uris="),"unlike song");
 var query=(TextBox)w.FindName("Query");
 query.Text="test";
 var searchOne=(Task)Call("Find");
 var searchTwo=(Task)Call("Find");
 await (Task)Call("Show","Settings");
 api.delayed.SetResult(null);
 await Task.WhenAll(searchOne,searchTwo);
 Check(api.searches==1,"overlapping searches share a request");
 Check(rows.Items.Count==0&&(string)Field("page")=="Settings","discard old search after navigation");
 ((System.Collections.IDictionary)Field("cache")).Clear();
 api.incomplete=true;await (Task)Call("Show","Spotify Connect");
 Check(!(bool)Field("fetching")&&((Button)w.FindName("Retry")).IsVisible,"incomplete page unlocks retry");
 api.incomplete=false;Click("Retry");await Task.Delay(300);
 Check(rows.Items.Count==2&&!((Button)w.FindName("Retry")).IsVisible,"retry bypasses invalid page cache");
 ((System.Collections.IDictionary)Field("cache")).Clear();api.limited=true;
 await (Task)Call("Show","Spotify Connect");
 var retry=(Button)w.FindName("Retry");
 Check(retry.IsVisible&&!retry.IsEnabled,"rate-limited list disables retry");
 await Task.Delay(1300);
 Check(retry.IsEnabled&&!((DispatcherTimer)Field("retryTimer")).IsEnabled,"retry unlocks without polling");
 api.limited=false;Click("Retry");await Task.Delay(250);
 Check(rows.Items.Count==2,"library recovers after rate limit");
 api.mutedDevice=true;await (Task)sync.Invoke(remote,null);Call("Refresh");
 Check(!vol.IsEnabled&&!((Button)w.FindName("Mute")).IsEnabled,"unsupported device");
 Click("Mini");api.disconnected=true;Click("Next");await Task.Delay(350);
 Check(!((Button)w.FindName("Play")).IsEnabled&&((Button)w.FindName("Endpoint")).IsVisible&&((TextBlock)w.FindName("Artist")).Text.Contains("device"),"disconnected compact player has a device picker");
 Shot("mini-disconnected");Click("Mini");
 api.disconnected=false;api.noDevice=true;
 int before=api.requests;
 await (Task)Call("Activate",rows.Items[0]);
 Check((string)Field("page")=="Devices"&&rows.Items.Count==0&&Field("playOnDevice")!=null,"retain song while waiting for a device");
 w.UpdateLayout();Shot("no-device");
 var primary=((WrapPanel)w.FindName("Primary")).Children.OfType<Button>();
 Check(primary.Any(x=>(string)x.Content=="Enable hush playback")&&!primary.Any(x=>(string)x.Content=="Open web player"),"old grants offer streaming consent without requiring a web player");
 api.discovered=true;
 await (Task)Call("Show","Devices");
 Check(api.requests==before&&rows.Items.Count==1&&Field("playOnDevice")!=null,"refresh does not start playback");
 await (Task)Call("Activate",rows.Items[0]);
 Check(api.last.Contains("play?device_id=desk")&&api.body.Contains(":third")&&Field("playOnDevice")==null,"device click launches selected song once");
 var nav=(WrapPanel)w.FindName("Nav");
 var playlistButton=(Button)nav.Children[1];
 playlistButton.Focus();
 playlistButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 await Task.Delay(100);
 Check(playlistButton.IsKeyboardFocused&&playlistButton.FontWeight==FontWeights.SemiBold&&(string)Field("page")=="My playlists","keyboard navigation retains focus on the active sidebar button");
 api.deviceRead=new TaskCompletionSource<System.Net.Http.HttpResponseMessage>();
 var abandoned=(Task)Call("Show","Devices");
 Check(playlistButton.FontWeight==FontWeights.Normal&&nav.Children.Count==3,"sidebar clears selection without duplicating buttons");
 Check(!abandoned.IsCompleted,"device request is pending");
 await (Task)Call("Show","Settings");
 var message=((TextBlock)w.FindName("Status")).Text;
 api.deviceRead.SetException(new System.Net.Http.HttpRequestException("late device error"));
 await abandoned;
 Check((string)Field("page")=="Settings"&&message==((TextBlock)w.FindName("Status")).Text,"late device failure leaves settings intact");
 var hostField=app.GetType().GetField("host",BindingFlags.Instance|BindingFlags.NonPublic);
 var testHost=Activator.CreateInstance(hostField.FieldType,new object[]{fake,34});
 hostField.SetValue(app,testHost);
 hostField.FieldType.GetProperty("Id").SetValue(testHost,"desk");
 var rtype=remote.GetType();
 rtype.GetField("DeviceId").SetValue(remote,"desk");
 rtype.GetField("CurrentUri").SetValue(remote,"spotify:track:sample");
 rtype.GetField("Volume").SetValue(remote,34);
 rtype.GetProperty("Duration").SetValue(remote,200.0);
 rtype.GetProperty("Position").SetValue(remote,48.0);
 rtype.GetProperty("Playing").SetValue(remote,false);
 Call("UpdateIdleRelease");
 var idle=(DispatcherTimer)Field("idleRelease");
 Check(idle.IsEnabled&&idle.Interval==TimeSpan.FromSeconds(60),"release after one minute paused");
 Call("ReleaseIdlePlayer",null,EventArgs.Empty);
 Check(Field("host")!=null,"keep player until SDK confirms pause");
 hostField.FieldType.GetProperty("Paused").SetValue(testHost,true);
 Call("ReleaseIdlePlayer",null,EventArgs.Empty);
 Check(Field("host")==null&&!idle.IsEnabled&&(bool)rtype.GetField("Sleeping").GetValue(remote)&&rtype.GetField("DeviceId").GetValue(remote)==null,"release paused host and invalidate device");
 Check((double)rtype.GetProperty("Position").GetValue(remote)==48.0&&(int)rtype.GetField("Volume").GetValue(remote)==34,"sleep preserves position and level");
 await (Task)Call("RestoreVolume","desk",33);
 Check(api.last.Contains("volume_percent=34&device_id=desk"),"correct volume drift on resume");
 }catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
 finally{w.Close();File.Delete(file);File.Delete(second);File.Delete(nextLyrics);File.Delete(lrc);Directory.Delete(folder);}
}
}
