using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

// A single audio-only WebView2 controller. There is no browser window or local HTTP server.
sealed class PlaybackHost : IDisposable
{
    const string Page="https://hush.invalid/player";
    readonly TaskCompletionSource<string> ready=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Connect api;
    CoreWebView2Controller controller;
    bool closed,started;
    bool lowMemory,unsupported;
    readonly System.Windows.Threading.DispatcherTimer settle=new System.Windows.Threading.DispatcherTimer{
        Interval=TimeSpan.FromSeconds(8)
    };
    readonly int initialVolume;
    public bool Paused {get;private set;}
    public string Id {get;private set;}
    public event Action<string> Lost;
    public bool Audible {get{
        if(closed||controller==null)return false;
        try{return controller.CoreWebView2.IsDocumentPlayingAudio;}
        catch(System.Runtime.InteropServices.COMException){return false;}
        catch(InvalidOperationException){return false;}
    }}
    public PlaybackHost(Connect account,int volume=35){
        api=account;initialVolume=Math.Max(0,Math.Min(100,volume));
    }

    public async Task<string> Start(IntPtr parent)
    {
        if(closed)throw new ObjectDisposedException("hush player");
        if(!started){
            started=true;
            Initialize(parent);
        }
        if(await Task.WhenAny(ready.Task,Task.Delay(30000))!=ready.Task)
            Fail("Spotify took too long to connect. Check your connection and retry.");
        return await ready.Task;
    }
    async void Initialize(IntPtr parent)
    {
        try{
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SILENT","Playback");
            var options=new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disable-gpu");
            var env=await CoreWebView2Environment.CreateAsync(null,folder,options);
            if(closed)return;
            var created=await env.CreateCoreWebView2ControllerAsync(parent);
            if(closed){created.Close();return;}
            controller=created;
            // Chromium suspends protected audio for a hidden controller.
            controller.DefaultBackgroundColor=System.Drawing.Color.Transparent;
            controller.Bounds=new System.Drawing.Rectangle(0,0,1,1);
            controller.IsVisible=true;
            var core=controller.CoreWebView2;
            // Wait until the playback processes actually exist. A request on the
            // blank page misses the media service and the SDK's separate frame.
            settle.Tick+=OnSettled;
            core.IsDocumentPlayingAudioChanged+=OnAudioChanged;
            core.Settings.AreBrowserAcceleratorKeysEnabled=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.AreDefaultScriptDialogsEnabled=false;
            core.Settings.IsStatusBarEnabled=false;
            core.NewWindowRequested+=(s,e)=>e.Handled=true;
            core.NavigationStarting+=(s,e)=>e.Cancel=e.Uri!=Page;
            core.AddWebResourceRequestedFilter(Page,CoreWebView2WebResourceContext.Document);
            core.WebResourceRequested+=(s,e)=>{
                if(e.Request.Uri!=Page)return;
                string html;
                using(var reader=new StreamReader(typeof(PlaybackHost).Assembly.GetManifestResourceStream("player.html")))
                    html=reader.ReadToEnd().Replace("__LEVEL__",initialVolume.ToString(System.Globalization.CultureInfo.InvariantCulture));
                var stream=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(html));
                e.Response=env.CreateWebResourceResponse(stream,200,"OK","Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nX-Frame-Options: DENY");
            };
            core.ProcessFailed+=(s,e)=>{
                if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited||
                   e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited)
                    Fail("The audio player stopped. Select a song to reconnect.");
            };
            core.WebMessageReceived+=Receive;
            core.Navigate(Page);
        }catch(Exception ex){Fail("Cannot start the built-in player. Check Microsoft Edge WebView2 Runtime. ("+ex.GetType().Name+")");}
    }

    void MemoryTarget(bool low){
        if(closed||unsupported||controller==null||low==lowMemory)return;
        try{
            controller.CoreWebView2.MemoryUsageTargetLevel=low?
                CoreWebView2MemoryUsageTargetLevel.Low:CoreWebView2MemoryUsageTargetLevel.Normal;
            lowMemory=low;
        }catch(NotImplementedException){unsupported=true;}
        catch(System.Runtime.InteropServices.COMException){unsupported=true;}
        catch(InvalidOperationException){unsupported=true;}
    }
    void OnAudioChanged(object sender,object args){
        if(closed||unsupported||lowMemory)return;
        if(Audible)settle.Start();else settle.Stop();
    }
    void OnSettled(object sender,EventArgs args){
        settle.Stop();
        if(!closed&&Audible)MemoryTarget(true);
    }
    void TrackChanged(){
        // Let the SDK buffer normally. Coalesce fast skips into one settling period.
        settle.Stop();
        MemoryTarget(false);
        OnAudioChanged(null,null);
    }
    async void Receive(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try{
            if(closed||e.Source!=Page||controller.CoreWebView2.Source!=Page)return;
            string message=e.TryGetWebMessageAsString();
            if(message=="authorize"){
                string access=await api.PlayerAccess();
                if(!closed&&controller.CoreWebView2.Source==Page)
                    controller.CoreWebView2.PostWebMessageAsString(access);
            }else if(message.StartsWith("ready:",StringComparison.Ordinal)&&message.Length>6){
                Id=message.Substring(6);
                ready.TrySetResult(Id);
            }else switch(message){
                case "track":TrackChanged();break;
                case "paused":Paused=true;break;
                case "playing":Paused=false;break;
                case "initialization_error":Fail("This WebView2 runtime cannot play protected Spotify audio.");break;
                case "account_error":Fail("Spotify Premium is required for the built-in player.");break;
                case "authentication_error":Fail("Spotify declined playback. In Devices, choose Enable hush playback.");break;
                case "sdk_error":Fail("Could not load Spotify’s playback SDK. Check your connection.");break;
                case "autoplay_failed":Fail("Windows blocked audio playback. Select the track again.");break;
                case "playback_error":Fail("Spotify could not play this track. Try another song.");break;
                case "offline":Fail("The built-in player disconnected. Select a song to reconnect.");break;
            }
        }catch(Exception ex){Fail(ex.Message);}
    }
    void Fail(string error){
        if(closed)return;
        Id=null;
        if(!ready.TrySetException(new InvalidOperationException(error))&&Lost!=null)Lost(error);
    }
    public void Dispose(){
        if(closed)return;
        closed=true;Id=null;
        settle.Stop();
        settle.Tick-=OnSettled;
        ready.TrySetCanceled();
        if(controller!=null){controller.Close();controller=null;}
    }
}

partial class App
{
    readonly System.Windows.Threading.DispatcherTimer idleRelease=new System.Windows.Threading.DispatcherTimer{
        Interval=TimeSpan.FromSeconds(60)
    };

    void UpdateIdleRelease(){
        if(host==null||host.Id==null||spotify.Playing&&spotify.DeviceId==host.Id){
            idleRelease.Stop();
            return;
        }
        if(!idleRelease.IsEnabled)idleRelease.Start();
    }

    void ReleaseIdlePlayer(object sender,EventArgs args){
        idleRelease.Stop();
        var active=host;
        if(active==null||active.Id==null)return;
        if(transport.CurrentCount==0||active.Audible||!active.Paused){
            UpdateIdleRelease();return;
        }
        if(spotify.DeviceId==active.Id){
            if(spotify.Playing)return;
            // Keep the paused UI, timeline and volume, never the audio or a stale Connect ID.
            spotify.Invalidate();
            spotify.Sleeping=spotify.CurrentUri!=null;
            spotify.DeviceId=null;
            if(!spotify.Sleeping)spotify.Clear();
        }
        StopHost();
        Refresh();
    }

    // Explicit launch action only. Preserve Spotify's live queue and playhead.
    async Task TransferHere(){
        int epoch=accountEpoch;
        await spotify.Sync();
        if(epoch!=accountEpoch||!spotify.Playing||!Api.CanStream)return;
        string source=spotify.DeviceId;
        if(string.IsNullOrEmpty(source))return;
        status.Text="Connecting to hush…";
        int level;
        if(!int.TryParse(Environment.GetEnvironmentVariable("HUSH_TRANSFER_VOLUME"),out level)||level<0||level>100)level=35;
        string id=await HostDevice(level);
        if(epoch!=accountEpoch)return;
        try{
            await spotify.Sync();
            if(epoch!=accountEpoch)return;
            if(!spotify.Playing||spotify.DeviceId!=source){
                StopHost();status.Text="Playback changed. Choose a device to continue.";return;
            }
            await Api.Api("me/player","PUT",new{device_ids=new[]{id},play=true});
        }catch{if(epoch==accountEpoch)StopHost();throw;}
        if(epoch!=accountEpoch)return;
        await local.Command("pause");
        player=spotify;
        status.Text="";
        await Task.Delay(1200);
        if(epoch==accountEpoch)await SyncPlayback();
    }

    // The updater passes only track, time and volume to the child. No state file or token.
    async Task ResumeOnPc(){
        string value=Environment.GetEnvironmentVariable("HUSH_RESUME");
        Environment.SetEnvironmentVariable("HUSH_RESUME",null);
        if(string.IsNullOrEmpty(value)||spotify.Playing||!Api.CanStream)return;
        var fields=value.Split('|');
        int seconds,level;
        if(fields.Length!=3||!System.Text.RegularExpressions.Regex.IsMatch(fields[0],"^spotify:track:[A-Za-z0-9]{22}$")
            ||!int.TryParse(fields[1],out seconds)||seconds<0||seconds>86400||
            !int.TryParse(fields[2],out level)||level<0||level>100)return;
        spotify.CurrentUri=fields[0];spotify.Volume=level;
        spotify.Duration=seconds+1;spotify.Position=seconds;
        spotify.Sleeping=true;spotify.Device="hush";spotify.DeviceId=null;spotify.CanVolume=true;
        await WakePlayer();
        await Task.Delay(1200);
        await SyncPlayback();
    }

    async Task RestoreVolume(string id,int reported){
        int? level=spotify.Volume;
        if(!level.HasValue||level.Value==reported)return;
        await Api.Api("me/player/volume?volume_percent="+level.Value+"&device_id="+Uri.EscapeDataString(id),"PUT");
    }

    async Task WakePlayer(){
        int epoch=accountEpoch;
        string uri=spotify.CurrentUri;
        int position=(int)spotify.Position;
        status.Text="Resuming in hush…";
        var id=await HostDevice();
        if(epoch!=accountEpoch||!spotify.Sleeping)return;
        try{
            // Transfer paused first so an existing context and queue survive reconnection.
            await Api.Api("me/player","PUT",new{device_ids=new[]{id},play=false});
            await Task.Delay(550);
            if(epoch!=accountEpoch)return;
            var state=await Api.Api("me/player");
            var item=state.ContainsKey("item")?state["item"] as System.Collections.Generic.Dictionary<string,object>:null;
            var device=state.ContainsKey("device")?state["device"] as System.Collections.Generic.Dictionary<string,object>:null;
            string query="?device_id="+Uri.EscapeDataString(id);
            if(epoch!=accountEpoch)return;
            bool transferred=device!=null&&device.ContainsKey("id")&&Equals(device["id"],id);
            if(transferred&&device.ContainsKey("volume_percent")&&device["volume_percent"] is int){
                await RestoreVolume(id,(int)device["volume_percent"]);
                if(epoch!=accountEpoch)return;
            }
            if(item!=null&&transferred&&item.ContainsKey("uri")&&Equals(item["uri"],uri)){
                await Api.Api("me/player/seek"+query+"&position_ms="+position*1000,"PUT");
                await Api.Api("me/player/play"+query,"PUT");
            }else{
                await Api.Api("me/player/play"+query,"PUT",new{uris=new[]{uri},position_ms=position*1000});
            }
            if(epoch!=accountEpoch)return;
            spotify.Invalidate();
            spotify.DeviceId=id;spotify.Sleeping=false;
            spotify.Position=position;spotify.Playing=true;
            sync=DateTime.UtcNow.AddSeconds(3);
            status.Text="";
        }catch{
            if(epoch==accountEpoch)StopHost();
            throw;
        }
    }
}
