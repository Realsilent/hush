using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class App
{
    readonly DispatcherTimer sleep=new DispatcherTimer();
    int sort;

    void InitActions(){
        w.Closed+=delegate{sleep.Stop();};
        sleep.Tick+=delegate{
            sleep.Stop();
            if(player.Playing)Send("pause");
        };
        rows.PreviewMouseRightButtonUp+=(s,e)=>{
            Row row=RowAt(e);
            if(row==null)return;
            e.Handled=true;SongMenu(row);
        };
        rows.PreviewKeyDown+=(s,e)=>{
            var row=rows.SelectedItem as Row;
            if((e.Key==Key.Apps||e.Key==Key.F10&&Keyboard.Modifiers==ModifierKeys.Shift)&&row!=null){
                e.Handled=true;SongMenu(row);
            }
        };
        Get<Button>("ShuffleMode").Click+=async delegate{
            await RunTransport(async()=>{
                if(player==local){
                    if(data.Queue.Count<2)return;
                    data.Queue=Engine.Run(2,"0",data.Queue).ToList();
                    if(local.FileName!=null&&data.Queue.Remove(local.FileName))data.Queue.Insert(0,local.FileName);
                    Save();if(page=="Queue")await Filter();status.Text="Shuffled local queue.";return;
                }
                bool next=!spotify.Shuffle;
                await Api.Api("me/player/shuffle?state="+(next?"true":"false"),"PUT");
                spotify.Shuffle=next;sync=DateTime.UtcNow.AddSeconds(3);
            });
        };
        Get<Button>("RepeatMode").Click+=async delegate{
            await RunTransport(async()=>{
                if(player==local){data.Repeat=(data.Repeat+1)%3;Save();return;}
                string next=spotify.RepeatMode=="off"?"context":spotify.RepeatMode=="context"?"track":"off";
                await Api.Api("me/player/repeat?state="+next,"PUT");
                spotify.RepeatMode=next;sync=DateTime.UtcNow.AddSeconds(3);
            });
        };
        Get<TextBox>("FilterLoaded").TextChanged+=delegate{ApplyFilter();};
        Get<Button>("SortLoaded").Click+=delegate{
            sort=(sort+1)%3;
            Get<Button>("SortLoaded").Content="Sort · "+new[]{"Added","Title","Artist"}[sort];
            ApplyFilter();
        };
        Get<Button>("ResetFilter").Click+=delegate{ToggleFilter();};
        w.PreviewKeyDown+=(s,e)=>{
            if(!q.IsVisible&&e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control&&page=="Spotify Connect"&&!lyricsOpen&&connected){
                e.Handled=true;ToggleFilter();
            }
        };
    }
    void UpdateModes(){
        var shuffle=Get<Button>("ShuffleMode");
        var repeat=Get<Button>("RepeatMode");
        bool on=player==spotify&&spotify.Shuffle;
        string mode=player==spotify?spotify.RepeatMode:new[]{"off","all","track"}[data.Repeat];
        shuffle.IsEnabled=player==local?data.Queue.Count>1:spotify.Device!=null;
        repeat.IsEnabled=player==local||spotify.Device!=null;
        shuffle.Foreground=(Brush)w.Resources[on?"Accent":"Ink"];
        repeat.Foreground=(Brush)w.Resources[mode=="off"?"Ink":"Accent"];
        shuffle.ToolTip=player==local?"Shuffle local queue":on?"Disable shuffle":"Enable shuffle";
        repeat.ToolTip="Repeat · "+mode;
        repeat.Content=mode=="track"?"\uE8ED":"\uE8EE";
    }
    void SetSleep(int minutes){
        sleep.Stop();
        if(minutes==0){status.Text="Sleep timer off.";return;}
        sleep.Interval=TimeSpan.FromMinutes(minutes);sleep.Start();
        status.Text="Playback will pause at "+DateTime.Now.AddMinutes(minutes).ToShortTimeString()+".";
    }
    void ToggleFilter(){
        var bar=Get<DockPanel>("Tools");var input=Get<TextBox>("FilterLoaded");
        if(bar.Visibility==Visibility.Visible){
            bar.Visibility=Visibility.Collapsed;input.Clear();sort=0;
            Get<Button>("SortLoaded").Content="Sort · Added";ApplyFilter();rows.Focus();
        }else{
            bar.Visibility=Visibility.Visible;input.Focus();ApplyFilter();
        }
    }
    void ApplyFilter(){
        if(feed==null||rows.ItemsSource!=feed)return;
        string needle=Get<TextBox>("FilterLoaded").Text.Trim();
        using(rows.Items.DeferRefresh()){
            rows.Items.Filter=needle.Length==0?null:new Predicate<object>(o=>{
                var row=(Row)o;
                return (row.Label+" "+row.Album).IndexOf(needle,StringComparison.CurrentCultureIgnoreCase)>=0;
            });
            rows.Items.SortDescriptions.Clear();
            if(sort!=0)rows.Items.SortDescriptions.Add(new SortDescription(sort==1?"Name":"By",ListSortDirection.Ascending));
        }
        status.Text=Get<DockPanel>("Tools").IsVisible?rows.Items.Count+" matches · loaded songs only":"";
    }
    MenuItem MenuAction(string name,Func<Task> work){
        var item=new MenuItem{Header=name,Padding=new Thickness(10,6,12,6)};
        item.Click+=async delegate{
            item.IsEnabled=false;
            await RunFree(async()=>{
                try{await work();}
                catch(Exception ex){
                    if(ex.Message.Contains("403"))status.Text="Access denied. Use Settings → Edit access and check playlist permissions.";
                    else throw;
                }
            });
        };
        return item;
    }
    ContextMenu PopupMenu(UIElement owner){
        var menu=new ContextMenu{PlacementTarget=owner,HasDropShadow=false,SnapsToDevicePixels=true,
            Template=(ControlTemplate)w.Resources["MenuSurface"],FontFamily=w.FontFamily,FontSize=14};
        foreach(var key in new[]{"Raised","Line","Ink","Muted"})menu.Resources[key]=w.Resources[key];
        menu.Resources[typeof(MenuItem)]=w.Resources["MenuEntry"];
        return menu;
    }
    ContextMenu songMenu;
    async void SongMenu(Row row){
        int epoch=accountEpoch;
        var menu=PopupMenu(rows);
        songMenu=menu;
        menu.Closed+=delegate{if(menu==songMenu)songMenu=null;};
        if(row.File!=null){
            bool current=player==local&&local.FileName==row.File;
            menu.Items.Add(MenuAction(current?(local.Playing?"Pause":"Resume"):"Play",()=>
                current?Dispatch("toggle",0,local,-1,0):Activate(row)));
            if(!data.Queue.Contains(row.File))menu.Items.Add(MenuAction("Add to queue",()=>{
                data.Queue.Add(row.File);Save();status.Text="Added to local queue.";return Done();
            }));
            if(!current&&data.Queue.Contains(row.File)&&page=="Queue")
                menu.Items.Add(MenuAction("Remove from queue",async()=>{data.Queue.Remove(row.File);Save();await Filter();}));
            bool favorite=data.Likes.Contains(row.File);
            menu.Items.Add(MenuAction(favorite?"Remove from favorites":"Add to favorites",async()=>{
                if(favorite)data.Likes.Remove(row.File);else data.Likes.Add(row.File);
                Save();if(page=="Favorites")await Filter();
            }));
            if(data.Lists.Count>0){
                var localLists=new MenuItem{Header="Add to playlist"};
                foreach(var pair in data.Lists){
                    var option=MenuAction(pair.Key,()=>{pair.Value.Add(row.File);Save();status.Text="Added to "+pair.Key+".";return Done();});
                    option.IsEnabled=!pair.Value.Contains(row.File);localLists.Items.Add(option);
                }
                menu.Items.Add(localLists);
            }
            if(current)menu.Items.Add(MenuAction("Lyrics",()=>{ToggleLyrics();return Done();}));
            menu.Items.Add(MenuAction("Show in folder",()=>{
                System.Diagnostics.Process.Start("explorer.exe","/select,\""+row.File+"\"");return Done();
            }));
            menu.Items.Add(MenuAction("Copy file path",()=>{Clipboard.SetText(row.File);return Done();}));
            menu.IsOpen=true;return;
        }
        if(string.IsNullOrEmpty(row.Uri)){
            if(row.Open!=null)menu.Items.Add(MenuAction(page=="Devices"?(playOnDevice!=null?"Play here":"Use this device"):"Open",()=>Activate(row)));
            if(page=="Devices")menu.Items.Add(MenuAction("Refresh devices",()=>Show("Devices")));
            if(!string.IsNullOrEmpty(row.Link))menu.Items.Add(MenuAction("Copy Spotify link",()=>{Clipboard.SetText(row.Link);return Done();}));
            if(menu.Items.Count>0)menu.IsOpen=true;
            return;
        }
        string encoded=Uri.EscapeDataString(row.Uri);
        menu.Items.Add(MenuAction("Add to Spotify queue",async()=>{
            if(epoch!=accountEpoch)return;
            await Api.Api("me/player/queue?uri="+encoded,"POST");
            status.Text="Added to Spotify queue.";
        }));
        var add=new MenuItem{Header="Add to playlist",Padding=new Thickness(10,6,12,6)};
        add.Items.Add(new MenuItem{Header="Loading…",IsEnabled=false});
        add.SubmenuOpened+=async (s,e)=>{
            if(e.OriginalSource!=add||add.Tag!=null)return;
            add.Tag=true;
            await PopulateLists(add,row.Uri,epoch,0);
        };
        menu.Items.Add(add);
        var like=new MenuItem{Header="Checking liked songs…",IsEnabled=false};
        menu.Items.Add(like);
        bool playing=player==spotify&&row.Link!=null&&spotify.Link==row.Link;
        menu.Items.Add(MenuAction(playing?(spotify.Playing?"Pause":"Resume"):"Play",()=>
            playing?Dispatch("toggle",0,spotify,-1,0):Activate(row)));
        if(!string.IsNullOrWhiteSpace(row.By))
            menu.Items.Add(MenuAction("Search for artist",()=>{FocusSearch();q.Text=row.By;return Done();}));
        if(!string.IsNullOrWhiteSpace(row.Album))
            menu.Items.Add(MenuAction("Search for album",()=>{FocusSearch();q.Text=row.Album;return Done();}));
        if(!string.IsNullOrEmpty(row.Link)){
            menu.Items.Add(MenuAction("Copy Spotify link",()=>{Clipboard.SetText(row.Link);return Done();}));
            menu.Items.Add(MenuAction("Open Spotify",()=>{Link(row.Link);return Done();}));
        }
        menu.IsOpen=true;
        try{
            bool saved=page=="Spotify Connect"||page=="Liked songs"||
                Convert.ToBoolean((await Api.Api("me/library/contains?uris="+encoded))["saved"]);
            if(epoch!=accountEpoch||!menu.IsOpen)return;
            menu.Items[2]=MenuAction(saved?"Unlike":"Like",async()=>{
                if(accountEpoch!=epoch)return;
                await Api.Api("me/library?uris="+encoded,saved?"DELETE":"PUT");
                cache.Clear();
                if(page=="Spotify Connect"||page=="Liked songs")await Show(page);
                status.Text=saved?"Removed from Liked Songs.":"Added to Liked Songs.";
            });
        }catch(Exception ex){like.Header="Like unavailable";like.ToolTip=ex.Message;}
    }
    async Task PopulateLists(MenuItem parent,string uri,int epoch,int offset){
        try{
            var response=await Cached("me/playlists?limit=20&offset="+offset);
            if(epoch!=accountEpoch)return;
            parent.Items.Clear();
            foreach(var record in Items(response,"items")){
                string id=record["id"] as string;
                if(string.IsNullOrEmpty(id))continue;
                parent.Items.Add(MenuAction((string)record["name"],async()=>{
                    if(epoch!=accountEpoch)return;
                    await Api.Api("playlists/"+Uri.EscapeDataString(id)+"/items","POST",new{uris=new[]{uri}});
                    cache.Clear();status.Text="Added to "+record["name"]+".";
                }));
            }
            if(response.ContainsKey("next")&&response["next"]!=null){
                var next=new MenuItem{Header="More playlists"};
                next.Items.Add(new MenuItem{Header="Loading…",IsEnabled=false});
                next.SubmenuOpened+=async (s,e)=>{
                    if(e.OriginalSource!=next||next.Tag!=null)return;
                    next.Tag=true;await PopulateLists(next,uri,epoch,offset+20);
                };
                parent.Items.Add(next);
            }
            if(parent.Items.Count==0)parent.Items.Add(new MenuItem{Header="No playlists",IsEnabled=false});
        }catch(Exception ex){
            parent.Items.Clear();parent.Items.Add(new MenuItem{Header=ex.Message,IsEnabled=false});parent.Tag=null;
        }
    }
}
