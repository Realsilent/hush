using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Json=System.Collections.Generic.Dictionary<string,object>;

partial class App
{
    // Only the window owning the activation event touches this marker.
    // Never store a track name, device identifier or exception text here.
    bool SessionMarker(bool running){
        try{
            string folder=Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            using(var marker=new FileStream(Path.Combine(folder,"session.state"),
                FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                bool interrupted=marker.ReadByte()==1;
                marker.Position=0;
                marker.WriteByte(running?(byte)1:(byte)0);
                return interrupted;
            }
        }catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }

    // A second launch focuses this window instead of opening another callback listener.
    int RunDesktop(Application app){
        bool owner;
        using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\hush.desktop.activate",out owner)){
            if(!owner){signal.Set();return 0;}
            var listener=ThreadPool.RegisterWaitForSingleObject(signal,delegate{
                w.Dispatcher.BeginInvoke(new Action(()=>{
                    if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
                    w.Activate();
                }));
            },null,Timeout.Infinite,false);
            if(SessionMarker(true)&&!readOnlySettings&&!recovered)
                w.ContentRendered+=InterruptedNotice;
            try{
                int result=app.Run(w);
                if(result==0)SessionMarker(false);
                return result;
            }
            finally{listener.Unregister(null);}
        }
    }
    void InterruptedNotice(object sender,EventArgs e){
        w.ContentRendered-=InterruptedNotice;
        MessageBox.Show(w,"hush closed unexpectedly. Your last saved settings are loaded. Open Local music → More → Queue to check your saved queue. Local playback will wait for you.",
            "hush recovery",MessageBoxButton.OK,MessageBoxImage.Information);
    }
    bool isolated, changingQuery, updating;
    int route, accountEpoch;
    string beforeSearch="Spotify Connect";
    readonly Dictionary<string,Tuple<DateTime,Json>> cache=new Dictionary<string,Tuple<DateTime,Json>>();
    readonly SemaphoreSlim transport=new SemaphoreSlim(1,1);
    readonly int[] edits=new int[2], remembered={50,50};
    readonly bool[] pending=new bool[2];
    Rect bounds;
    WindowState previousState;
    bool Motion {get{return !data.Gaming&&!data.ReduceMotion&&SystemParameters.ClientAreaAnimation&&w.WindowState!=WindowState.Minimized;}}
    void Fade(UIElement target){
        if(Motion)target.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.65,1,TimeSpan.FromMilliseconds(140)){FillBehavior=FillBehavior.Stop});
    }
    readonly Dictionary<string,Task<Json>> inFlight=new Dictionary<string,Task<Json>>();
    async Task<Json> Cached(string path){
        Tuple<DateTime,Json> hit;
        if(cache.TryGetValue(path,out hit)&&hit.Item1>DateTime.UtcNow)return hit.Item2;
        int epoch=accountEpoch;
        string key=epoch+"|"+path;
        Task<Json> request;
        if(inFlight.TryGetValue(key,out request))return await request;
        request=Api.Api(path);
        inFlight.Add(key,request);
        Json result;
        try{result=await request;}
        finally{inFlight.Remove(key);}
        if(epoch==accountEpoch){
            if(cache.Count>=8)cache.Remove(cache.OrderBy(p=>p.Value.Item1).First().Key);
            cache[path]=Tuple.Create(DateTime.UtcNow.AddSeconds(45),result);
        }
        return result;
    }
    async Task RunFree(Func<Task> action){
        try{await action();}
        catch(Exception ex){status.Text=ex.Message;Get<StackPanel>("Transport").ToolTip=ex.Message;}
        finally{Refresh();}
    }
    async Task Activate(Row row){
        if(row==null)return;
        if(row.File!=null){await RunTransport(()=>Start(row.File));return;}
        if(row.Open==null)return;
        if(row.Browse){await RunFree(row.Open);return;}
        await RunTransport(row.Open);
    }
    async Task RunTransport(Func<Task> action){
        int epoch=accountEpoch;
        await transport.WaitAsync();
        try{if(epoch==accountEpoch)await RunFree(action);}
        finally{transport.Release();}
    }
    Row RowAt(MouseButtonEventArgs e){
        var source=e.OriginalSource as DependencyObject;
        var box=source==null?null:ItemsControl.ContainerFromElement(rows,source) as ListBoxItem;
        return box==null?null:box.Content as Row;
    }
    void WireSlider(Slider slider){
        // Capture from the rail as well as the thumb. WPF's move-to-point
        // handles the first click only and otherwise loses drag updates.
        Action<MouseEventArgs> move=e=>{
            double fraction=(e.GetPosition(slider).X-4)/Math.Max(1,slider.ActualWidth-8);
            slider.Value=Math.Round(slider.Maximum*Math.Max(0,Math.Min(1,fraction)));
        };
        slider.ValueChanged+=(s,e)=>{
            // Animate the visual only. Keyboard input and the pending command
            // always see the new value, even mid-transition.
            if(updating||!Motion||slider.IsMouseCaptureWithin||Math.Abs(e.NewValue-e.OldValue)<2)return;
            var track=slider.Template==null?null:slider.Template.FindName("PART_Track",slider) as System.Windows.Controls.Primitives.Track;
            if(track==null||!track.IsVisible)return;
            var transition=new DoubleAnimation(e.OldValue,e.NewValue,TimeSpan.FromMilliseconds(155)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            track.BeginAnimation(System.Windows.Controls.Primitives.Track.ValueProperty,transition);
        };
        slider.PreviewMouseLeftButtonDown+=(s,e)=>{
            slider.Focus();
            var rail=slider.Template.FindName("PART_Track",slider) as System.Windows.Controls.Primitives.Track;
            if(rail!=null)rail.BeginAnimation(System.Windows.Controls.Primitives.Track.ValueProperty,null);
            if(slider.CaptureMouse()){
                e.Handled=true;move(e);
                if(Motion)slider.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.7,1,TimeSpan.FromMilliseconds(140)){FillBehavior=FillBehavior.Stop});
            }
        };
        slider.PreviewMouseMove+=(s,e)=>{
            if(slider.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed){move(e);e.Handled=true;}
        };
        slider.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(slider.IsMouseCaptured){move(e);slider.ReleaseMouseCapture();e.Handled=true;}
        };
        slider.PreviewMouseWheel+=(s,e)=>{
            slider.Value=Math.Max(0,Math.Min(slider.Maximum,slider.Value+Math.Sign(e.Delta)*slider.LargeChange));
            e.Handled=true;
        };
    }
    void InitInteraction(){
        InitLyrics();
        Row down=null;
        rows.PreviewMouseLeftButtonDown+=(s,e)=>{
            down=e.ClickCount==1&&Keyboard.Modifiers==ModifierKeys.None?RowAt(e):null;
        };
        rows.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent,new MouseButtonEventHandler(async (s,e)=>{
            var hit=down;down=null;
            if(hit!=null&&hit==RowAt(e)&&Keyboard.Modifiers==ModifierKeys.None)await Activate(hit);
        }),true);
        Get<Button>("Mini").Click+=delegate{ToggleMini();};
        Get<Button>("ExitMini").Click+=delegate{w.Close();};
        Hook("LocalAccess",()=>Show("Local music"));
        Get<Button>("FindFromLyrics").Click+=delegate{FocusSearch();};
        w.MouseLeftButtonDown+=(s,e)=>{if(mini&&e.LeftButton==MouseButtonState.Pressed)w.DragMove();};
        w.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>{
            var button=e.OriginalSource as Button;if(button!=null)Fade(button);
        }),true);
        Get<Button>("Play").Click+=delegate{Send("toggle");};
        Get<Button>("Next").Click+=delegate{Send("next");};
        Get<Button>("Prev").Click+=delegate{Send("previous");};
        var vol=Get<Slider>("Volume");
        Get<Button>("Mute").Click+=delegate{
            int source=player==local?0:1;
            vol.Value=vol.Value>0?0:remembered[source];
            Fade(vol);
        };
        WireSlider(vol);
        vol.ValueChanged+=delegate{if(!updating)EditSlider(vol,0);};
        var seek=Get<Slider>("Seek");
        WireSlider(seek);
        seek.ValueChanged+=delegate{if(!updating)EditSlider(seek,1);};
        filter.Interval=TimeSpan.FromMilliseconds(240);
        filter.Tick+=async delegate{filter.Stop();await RunFree(Find);};
        Get<Button>("ClearQuery").Click+=delegate{q.Clear();q.Focus();};
        q.TextChanged+=delegate{
            Hint();if(q.Text.Length==0)Get<Button>("SearchLink").Content="Search    Ctrl+K";
            Get<Button>("ClearQuery").Visibility=q.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            if(changingQuery)return;
            filter.Stop();
            filter.Interval=TimeSpan.FromMilliseconds(IsLocal()?110:q.Text.Length==0?1:260);
            filter.Start();
        };
        w.PreviewKeyDown+=async (s,e)=>{
            bool typing=Keyboard.FocusedElement is TextBox||e.OriginalSource is TextBox;
            if(q.IsVisible&&(e.Key==Key.L||e.Key==Key.Space||e.Key==Key.Left||e.Key==Key.Right))return;
            if(typing&&e.Key!=Key.Escape&&e.Key!=Key.Enter&&e.Key!=Key.Down&&e.Key!=Key.K)return;
            if(lyricsOpen&&e.Key==Key.Space){if(!e.IsRepeat)Send("toggle");}
            else if(e.Key==Key.K&&Keyboard.Modifiers==ModifierKeys.Control){
                if(mini)ToggleMini();
                FocusSearch();
            }else if(player==local&&e.Key==Key.L&&(Keyboard.Modifiers==ModifierKeys.Control||(!(e.OriginalSource is TextBox)&&Keyboard.Modifiers==ModifierKeys.None))){
                if(mini)ToggleMini();
                ToggleLyrics();
            }else if(e.Key==Key.Escape){
                if(mini)ToggleMini();
                else if(q.IsVisible)HideSearch();
                else if(lyricsOpen)CloseLyrics();
                else if(Get<DockPanel>("Tools").IsVisible)ToggleFilter();
                else if(q.Text.Length>0)q.Clear();
                else return;
            }else if(e.Key==Key.Enter&&q.IsFocused){
                filter.Stop();e.Handled=true;HideSearch();await RunFree(Find);return;
            }else if(e.Key==Key.Down&&q.IsFocused&&rows.Items.Count>0){
                HideSearch();rows.SelectedIndex=0;rows.ScrollIntoView(rows.Items[0]);rows.UpdateLayout();
                var first=rows.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem;
                if(first!=null)first.Focus();
            }else if(e.Key==Key.Enter&&rows.IsKeyboardFocusWithin){if(!e.IsRepeat)Open();}
            else if(e.Key==Key.MediaPlayPause||(e.Key==Key.Space&&!(e.OriginalSource is TextBox)&&!(e.OriginalSource is Button)&&Keyboard.Modifiers==ModifierKeys.None)){if(!e.IsRepeat)Send("toggle");}
            else if((e.Key==Key.Left||e.Key==Key.Right)&&!(e.OriginalSource is TextBox)&&!(e.OriginalSource is Slider)&&seek.IsEnabled)
                seek.Value=Math.Max(0,Math.Min(seek.Maximum,seek.Value+(e.Key==Key.Left?-5:5)));
            else if(e.Key==Key.MediaNextTrack)Send("next");
            else if(e.Key==Key.MediaPreviousTrack)Send("previous");
            else return;
            e.Handled=true;
        };
    }
    WeakReference priorFocus;
    void FocusSearch(){
        if(!q.IsVisible)priorFocus=new WeakReference(Keyboard.FocusedElement);
        CloseLyrics();Get<Grid>("SearchLayer").Visibility=Visibility.Visible;q.Focus();q.SelectAll();
    }
    void HideSearch(){
        Get<Grid>("SearchLayer").Visibility=Visibility.Collapsed;
        Get<Button>("SearchLink").Content=q.Text.Length==0?"Search    Ctrl+K":"Search · "+(q.Text.Length>14?q.Text.Substring(0,14)+"…":q.Text);
        var previous=priorFocus==null?null:priorFocus.Target as UIElement;
        priorFocus=null;
        if(q.Text.Length==0&&previous!=null&&previous.IsVisible&&previous.Focus())return;
        if(rows.Items.Count==0||!rows.Focus())Get<Button>("SearchLink").Focus();
    }
    async Task Find(){
        if(IsLocal()){await Filter();return;}
        if(string.IsNullOrWhiteSpace(q.Text)){
            if(page=="Search Spotify")await Show(beforeSearch);
            return;
        }
        if(!connected){
            string term=q.Text;
            await Show("Local music");
            q.Text=term;q.Focus();q.CaretIndex=term.Length;return;
        }
        if(page!="Search Spotify"){
            beforeSearch=page;await Show("Search Spotify");
        }
        await Search();
    }
    async void Send(string name,int value=0){
        await RunFree(()=>Dispatch(name,value,player,-1,0));
    }
    async Task Dispatch(string name,int value,IPlayer target,int index,int version){
        await transport.WaitAsync();
        try{
            if(player!=target||index>=0&&edits[index]!=version)return;
            Get<StackPanel>("Transport").ToolTip=null;
            if(name=="toggle")name=target.Playing?"pause":"play";
            if(target==spotify&&spotify.Sleeping){
                if(name=="pause")return;
                if(name=="volume"){spotify.Volume=value;return;}
                if(name=="seek"){spotify.Position=value;return;}
                await WakePlayer();
                if(name=="play")return;
            }
            await target.Command(name,value);
            if(name=="pause")AnimateQuiet();
            if(name=="volume"){
                if(target==local)data.Volume=value;
                else spotify.Volume=value;
            }
            if(target==spotify){
                sync=DateTime.UtcNow.AddSeconds(name=="volume"?4:2);
                if(name=="volume")spotify.KeepVolume(value);
            }
            else if(name!="seek"&&name!="volume")Save();
        }finally{transport.Release();}
    }
    async void EditSlider(Slider slider,int index){
        int version=++edits[index],value=(int)Math.Round(slider.Value);
        var target=player;
        string device=spotify.DeviceId;
        pending[index]=true;
        if(index==0)Level(value);
        else Get<TextBlock>("Time").Text=Stamp(value);
        try{
            if(index==0&&target==local){
                await local.Command("volume",value);
                await Task.Delay(260);
                if(version==edits[0])Save();
                return;
            }
            await Task.Delay(index==1?180:110);
            if(edits[index]==version&&(target==local||device==spotify.DeviceId))await Dispatch(index==0?"volume":"seek",value,target,index,version);
        }catch(Exception ex){status.Text=ex.Message;Get<StackPanel>("Transport").ToolTip=ex.Message;}
        finally{if(edits[index]==version){pending[index]=false;Refresh();}}
    }
    void Level(int value){
        if(value>0)remembered[player==local?0:1]=value;
        Get<TextBlock>("Level").Text=value.ToString();
        Get<Button>("Mute").Content=value==0?"\uE74F":value<34?"\uE993":value<67?"\uE994":"\uE995";
    }
    void UpdateSliders(){
        updating=true;
        try{
            var vol=Get<Slider>("Volume");
            bool enabled=player==local||spotify.CanVolume&&spotify.Volume.HasValue;
            vol.IsEnabled=Get<Button>("Mute").IsEnabled=enabled;
            vol.ToolTip=enabled?"Volume":"Adjust volume on your playback device";
            if(!pending[0]&&!vol.IsMouseCaptureWithin){
                vol.Value=player==local?data.Volume:spotify.Volume??0;
                Level((int)vol.Value);
                if(!enabled)Get<TextBlock>("Level").Text="–";
            }
            var seek=Get<Slider>("Seek");
            if(!pending[1]&&!seek.IsMouseCaptureWithin){
                seek.Maximum=Math.Max(1,player.Duration);
                seek.Value=player.Position;
            }
            Get<TextBlock>("Time").Text=Stamp(seek.Value);
            Get<TextBlock>("Duration").Text=Stamp(player.Duration);
        }finally{updating=false;}
    }
    void ToggleMini(){
        CloseLyrics();
        mini=!mini;
        if(mini){
            previousState=w.WindowState;
            w.WindowState=WindowState.Normal;
            bounds=new Rect(w.Left,w.Top,w.Width,w.Height);
        }
        w.Topmost=mini;
        Get<Grid>("Body").Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        Get<Border>("MiniCover").Visibility=Get<Button>("ExitMini").Visibility=mini?Visibility.Visible:Visibility.Collapsed;
        Get<Button>("Lyrics").Visibility=mini||player==spotify?Visibility.Collapsed:Visibility.Visible;
        Get<Button>("Mini").ToolTip=mini?"Restore window (Esc)":"Compact player";
        w.MinHeight=mini?116:490;w.MinWidth=560;
        w.ResizeMode=mini?ResizeMode.NoResize:ResizeMode.CanResize;
        w.WindowStyle=mini?WindowStyle.None:WindowStyle.SingleBorderWindow;
        w.Width=mini?584:bounds.Width;w.Height=mini?124:bounds.Height;
        if(!mini){w.Left=bounds.Left;w.Top=bounds.Top;w.WindowState=previousState;}
        Caption();Layout();Fade(Get<DockPanel>("Deck"));
    }
}
