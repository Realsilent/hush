using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using Json = System.Collections.Generic.Dictionary<string, object>;

class Row
{
    string label;
    public void Prepare(){
            if(label==null&&File!=null){
                var folder=Path.GetDirectoryName(File);
                Album=Album??Path.GetFileName(folder);
                Cover=Path.Combine(folder,"cover.jpg");
                string name=Path.GetFileNameWithoutExtension(File);
                int split=name.IndexOf(" - ",StringComparison.Ordinal);
                Song=Song??(split>0?name.Substring(split+3):name);
                Performer=Performer??(split>0?name.Substring(0,split):Album);
                label=name+"   ·   "+Album;
            }
    }
    public string Label {
        get{Prepare();return label??"";}
        set{label=value;}
    }

    public string Uri,File, Link, Album, Cover, Length, Song, Performer;
    public int Number; public bool Inspected,Browse;
    public override string ToString(){return Label;}
    public string Name
    {
        get
        {
            if(Song!=null)return Song;var a = Label.Split('·')[0].Trim();
            int i = a.IndexOf(" - ", StringComparison.Ordinal);
            return File != null && i > 0 ? a.Substring(i + 3) : a;
        }
    }

    public string By
    {
        get
        {
            if(Performer!=null)return Performer;var a = Label.Split('·');
            int i = a[0].IndexOf(" - ", StringComparison.Ordinal);
            return File != null && i > 0 ? a[0].Substring(0, i) : a.Length > 1 ? a[1].Trim() : "";
        }
    }

    public Func<Task> Open;
}

partial class App
{
    Window w;
    T Get<T>(string id)
    {
        return (T)w.FindName(id);
    }

    TextBox q;
    ListBox rows;
    TextBlock status;
    State data;
    Local local = new Local();
    Remote spotify = new Remote();
    IPlayer player;
    Connect Api
    {
        get
        {
            return spotify.Client;
        }
    }

    string page;
    string[] library = new string[0];
    bool busy, mini, startLogin, resumeOnPc, transferHere;
    JavaScriptSerializer serializer;
    JavaScriptSerializer json {get{return serializer??(serializer=new JavaScriptSerializer{MaxJsonLength=32000000});}}
    string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SILENT", "settings.json");
    DispatcherTimer clock = new DispatcherTimer(), filter = new DispatcherTimer();
    DateTime sync;
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12; var app = new Application();
            var ui = new App{startLogin=args.Contains("--login"),resumeOnPc=args.Contains("--resume-on-pc"),transferHere=args.Contains("--transfer-here")};
            bool bench = args.Length > 0 && args[0] == "--bench";
            ui.Load(bench || (args.Length > 0 && args[0] == "--test"));
            if (bench)
                ui.w.ContentRendered += ui.Benchmark;
            if (args.Length > 0 && args[0] == "--test")
                return ui.Tests();
            if(bench)return app.Run(ui.w);
            return ui.RunDesktop(app);
        }
        catch (Exception e)
        {
            if (args.Contains("--test")||args.Contains("--bench"))
            {
                Console.Error.WriteLine(e);
                return 1;
            }

            string reason=e is DllNotFoundException||e is BadImageFormatException||e is EntryPointNotFoundException
                ?"Extract the entire Windows x64 package again. Keep hush.exe and silent_engine.dll in the same folder."
                :"Reopen hush to load the last saved settings. If this repeats, reinstall the complete package.";
            MessageBox.Show(reason+"\n\nError "+e.GetType().Name+" ("+e.HResult.ToString("X8")+")","hush stopped",MessageBoxButton.OK,MessageBoxImage.Error);
            return 1;
        }
    }

    void Save()
    {
        if(isolated)return;
        try
        {
            WriteSettings();
        }
        catch (Exception e)
        {
            status.Text = "Could not save settings · " + e.Message;
        }
    }

    async Task Guard(Func<Task> action)
    {
        if (busy)
        {
            status.Text = "Waiting for the current operation.";
            return;
        }

        busy = true;
        try
        {
            await action();
        }
        catch (Exception e)
        {
            status.Text = e.Message;
        }
        finally
        {
            busy = false;
            Refresh();
        }
    }

    void Hook(string name, Func<Task> f)
    {
        Get<Button>(name).Click += async delegate
        {
            await Guard(f);
        };
    }

    Button Add(Panel host, string title, Func<Task> action)
    {
        var b = new Button
        {
            Content = title
        };
        host.Children.Add(b);
        b.Click += async delegate
        {
            if(host==Get<WrapPanel>("Nav"))await RunFree(action);
            else await Guard(action);
        };
        return b;
    }

    void Extra(string title, Func<Task> action){
        var menu=Get<Button>("More").ContextMenu;
        var entry=new MenuItem{Header=title.Replace("_","__"),Padding=new Thickness(12,6,16,6)};
        entry.Click+=async delegate{await Guard(action);};
        menu.Items.Add(entry);
    }
    static string Stamp(double seconds){
        int total=(int)Math.Max(0,seconds);
        return total/60+":"+(total%60).ToString("00");
    }
    void Action(string title, Func<Task> f)
    {
        bool primary=title=="Play"||title=="Choose folder"||title=="Shuffle"||title=="Create"||title=="Search"||title=="Refresh"||title=="Open Spotify"||title=="Get Spotify Free";
        if(!primary&&page!="Settings"){Extra(title,f);return;}
        var button=Add(page=="Settings"?optionPanel:Get<WrapPanel>("Primary"), title, f);if(page=="Settings")StyleOption(button,title);
        if(title=="Shuffle"||title=="Choose folder"||title=="Search"||title=="Create"){
            button.Background=(Brush)w.Resources[title=="Shuffle"?"Accent":"Raised"];
            if(title=="Shuffle")button.Foreground=(Brush)w.Resources["Bg"];
            button.FontWeight=FontWeights.SemiBold;button.Padding=new Thickness(16,9,16,9);
        }
    }

    Task Done()
    {
        return Task.FromResult(0);
    }

    async Task SyncPlayback()
    {
        // Reserve the poll before awaiting, including for synchronous responses.
        var deadline=DateTime.UtcNow.AddSeconds(15);
        sync=deadline;
        if(spotify.Sleeping)return;
        await spotify.Sync();
        if(sync!=deadline)return; // A transport command scheduled its own refresh.
        double remaining=spotify.Duration-spotify.Position;
        if(spotify.Playing&&remaining>0&&remaining<14.5)
            sync=DateTime.UtcNow.AddSeconds(Math.Max(2,remaining+.5));
    }

    void Load(bool test)
    {
        w=(Window)Application.LoadComponent(new Uri("/hush;component/Main.xaml",UriKind.Relative));
        status = Get<TextBlock>("Status");
        q = Get<TextBox>("Query");
        rows = Get<ListBox>("Rows");
        var root=new FrameworkElementFactory(typeof(TrackView));root.Name="row";
        var template=new ControlTemplate(typeof(ListBoxItem)){VisualTree=root};
        foreach(var prop in new[]{UIElement.IsKeyboardFocusWithinProperty,ListBoxItem.IsSelectedProperty}){
            var trigger=new Trigger{Property=prop,Value=true};
            trigger.Setters.Add(new Setter(TrackView.HighlightProperty,new DynamicResourceExtension(prop==ListBoxItem.IsSelectedProperty?"Line":"Raised"),"row"));
            template.Triggers.Add(trigger);
        }
        var itemStyle=new Style(typeof(ListBoxItem));
        itemStyle.Setters.Add(new Setter(Control.TemplateProperty,template));
        rows.ItemContainerStyle=itemStyle;
        data = test ? new State() : Restore();
        w.SourceInitialized += delegate
        {
            handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            System.Windows.Interop.HwndSource.FromHwnd(handle).AddHook(Message);
            SetKeys(data.Keys);
            Caption();
        };
        local.Data = data;

        player = local;
        Api.Id = data.Client;
        local.Initialize=delegate{
        local.Audio.Volume=data.Volume/100.0;
        local.Audio.MediaOpened+=delegate(object sender,EventArgs e){
            if(sender==local.Audio&&player==local)Refresh();
        };
        local.Audio.MediaFailed+=LocalFailed;
        local.Audio.MediaEnded+=LocalEnded;
        };
        isolated=test;
        InitView(test);
        
        InitInteraction();
        InitActions();
        retryTimer.Tick+=delegate{UpdateRetry();};
        Get<Button>("Retry").Click+=async delegate{await RunFree(()=>LibraryPage(pageOffset));};
        rows.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(async (sender,e)=>{
            if(canAppend&&!fetching&&e.ExtentHeight-e.VerticalOffset-e.ViewportHeight<12)
                await RunFree(()=>LibraryPage(pageOffset));
        }));
        Get<TextBlock>("Track").MouseLeftButtonUp += delegate
        {
            if (player == spotify)
                Link(spotify.Link);
        };
        idleRelease.Tick+=ReleaseIdlePlayer;
        clock.Tick += async delegate
        {
            if (player == spotify && !data.Gaming && !busy && DateTime.UtcNow >= sync && DateTime.UtcNow >= Api.RetryAt)
            {
                await RunFree(SyncPlayback);
            }
            else if(player.Playing){
                var seek=Get<Slider>("Seek");
                if(pending[1]||seek.IsMouseCaptureWithin)return;
                updating=true;
                try{
                    seek.Value=player.Position;
                    Get<TextBlock>("Time").Text=Stamp(seek.Value);
                }finally{updating=false;}
                if(data.Gaming&&lyricsOpen)FollowLine();
            }
        };
        w.StateChanged += delegate
        {
            Caption();
            UpdateClock();
        };
        w.Closed += delegate
        {
            StopHost();
            clock.Stop();retryTimer.Stop();
            if(local.Audio!=null)local.Audio.Close();
            if (!test)
                Save();
        };
        Configure();
        Refresh();
        if(recovered||readOnlySettings)w.ContentRendered+=RecoveryNotice;
        w.Loaded += async delegate
        {
            await Guard(() => Show(!test ? "Spotify Connect" : "Local music"));
            if(startLogin && !connected)Get<Button>("SignIn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(transferHere&&connected)await RunTransport(TransferHere);
            else if(resumeOnPc&&connected)await RunTransport(ResumeOnPc);
        };
    }

    void RecoveryNotice(object sender,EventArgs e)
    {
        w.ContentRendered-=RecoveryNotice;
        MessageBox.Show(w,readOnlySettings
            ?"No readable settings copy was found. Changes to settings and local playlists won’t be saved this session. Close hush and restore settings.json in %LOCALAPPDATA%\\SILENT from a known good backup."
            :"hush recovered your settings from a previous save. Check your playlists and volume before playing.",
            "hush recovery",MessageBoxButton.OK,MessageBoxImage.Information);
    }

    void LocalFailed(object sender, ExceptionEventArgs e)
    {
        if(sender!=local.Audio)return;
        local.Playing=false;
        local.FileName=null;
        if(player!=local)return;
        status.Text="Cannot decode this file or access audio output.";
        Refresh();
    }

    void LocalEnded(object sender, EventArgs e)
    {
        if(sender!=local.Audio||player!=local||!local.Playing)return;
        local.Playing=false;
        if(data.Repeat==2){
            local.Audio.Position=TimeSpan.Zero;
            local.Audio.Play();
            local.Playing=true;
        }else if(data.Repeat==1||data.Queue.IndexOf(local.FileName)+1<data.Queue.Count)
            Advance();
        else {
            local.Audio.Stop();
            Refresh();
        }
    }

    void Configure()
    {
        string[] colors;
        switch (data.Theme)
        {
            case "OLED Black":
                colors = new[]
                {
                    "#000000",
                    "#080808",
                    "#191919",
                    "#FFFFFF",
                    "#BBBBBB",
                    "#A78BFA"
                };
                break;
            case "Graphite":
                colors = new[]
                {
                    "#202124",
                    "#292B30",
                    "#343840",
                    "#F5F5F7",
                    "#ADB1BB",
                    "#72B4FF"
                };
                break;
            case "Arctic":
                colors = new[]
                {
                    "#F8FAFD",
                    "#EDF1F6",
                    "#DFE6EF",
                    "#192334",
                    "#586575",
                    "#395BD9"
                };
                break;
            case "Amethyst":
                colors = new[]
                {
                    "#150F21",
                    "#20182F",
                    "#34264A",
                    "#F8F2FF",
                    "#BBADCC",
                    "#BB86FF"
                };
                break;
            case "Crimson":
                colors = new[]
                {
                    "#120B0D",
                    "#211418",
                    "#311C22",
                    "#FFF2F3",
                    "#BD9DA6",
                    "#F45470"
                };
                break;
            default:
                colors = new[]
                {
                    "#121212",
                    "#1C1C1C",
                    "#1C1C1C",
                    "#F2F2F2",
                    "#A7A7A7",
                    "#A99CFF"
                };
                break;
        }

        if (data.Theme == "Custom" && Valid(data.Custom))
            colors = data.Custom;
        palette = colors;
        int i = 0;
        foreach (var key in new[]
        {
            "Bg",
            "Pane",
            "Raised",
            "Ink",
            "Muted",
            "Accent"
        }

        )
            w.Resources[key] = new BrushConverter().ConvertFromString(colors[i++]);

        Caption();
        Tint(albumColor);
        UpdateClock();
    }
    void UpdateClock(){
        clock.Interval = TimeSpan.FromSeconds(data.Gaming ? 5 : 1);
        if (w.WindowState == WindowState.Minimized)
            clock.Stop();
        else
            clock.Start();
    }

    void Refresh()
    {
        UpdateIdleRelease();
        UpdatePlayer();
        playGlyph.OpacityMask=masks[player.Playing?1:0];
        UpdateSliders();
        UpdateModes();
        CheckLyrics();
    }

    async void Open()
    {
        var row = rows.SelectedItem as Row;
        if (row != null)
            await Activate(row);
    }

    void Link(string url)
    {
        if (url != null && url.StartsWith("https://open.spotify.com/", StringComparison.Ordinal))
            Process.Start(url);
    }

    bool IsLocal()
    {
        return page == "Local music" || page == "Favorites" || page == "Queue" || page == "History" || (page ?? "").StartsWith("List / ");
    }

    List<string> Source()
    {
        if (page == "Favorites")
            return data.Likes;
        if (page == "History")
            return data.History;
        if (page == "Queue")
            return data.Queue;
        if (page.StartsWith("List / "))
            return data.Lists[page.Substring(7)];
        return library.ToList();
    }

    IEnumerable<string> Selected()
    {
        return rows.SelectedItems.Cast<Row>().Select(x => x.File).Where(x => x != null).ToArray();
    }

    int generation;
    async Task Filter()
    {
        int ticket = ++generation;
        string query = q.Text;
        var files = Source();
        var result = await Task.Run(() => (query.Length == 0 ? files.AsEnumerable() : Engine.Run(1, query, files)).Select((f,i) => new Row {Number=i+1,File=f}).ToList());
        if (ticket != generation)
            return;
        rows.ItemsSource = result;
        
        var summary=Get<TextBlock>("Summary");summary.Visibility=Visibility.Visible;summary.Text=result.Count==0?"No matching tracks.":result.Count+" tracks";status.Text="";
    }

    async Task Start(string file)
    {
        if (player == spotify && spotify.Playing)
            await spotify.Command("pause");
        StopHost();
        if(spotify.Sleeping)spotify.Clear();
        player = local;
        if (page != "Queue")
            data.Queue = rows.Items.Cast<Row>().Select(r => r.File).ToList();
        local.Start(file);
        Save();
    }

    string DatabasePath
    {
        get
        {
            return Path.ChangeExtension(path, "sqlite");
        }
    }

    async Task Scan(bool cached = false)
    {
        status.Text = "Reading folder…";
        string folder = data.Folder;
        var r = await Task.Run(() =>
        {
            using (var db = new Store(DatabasePath))
            {
                if (cached)
                {
                    var prior = db.Read(folder);
                    if (prior.Length > 0)
                        return new[]
                        {
                            "0"
                        }.Concat(prior).ToArray();
                }

                var found = Engine.Run(0, folder);
                if (found[0] == "0")
                    db.Replace(folder, found.Skip(1).ToArray());
                return found;
            }
        });
        library = r.Skip(1).ToArray();
        TrackView.Update(null,data.Gaming,true); await Filter();
        if (r[0] != "0")
            status.Text += "   ·   " + r[0] + " inaccessible entries";
    }

    int pageOffset; async Task Show(string title)
    {
        CloseLyrics();
        if(title!="Devices"||page!="Devices"){playOnDevice=null;pendingSong=null;}
        Get<DockPanel>("Tools").Visibility=Visibility.Collapsed;
        Get<TextBox>("FilterLoaded").Clear();sort=0;
        Get<Button>("SortLoaded").Content="Sort · Added";
        Get<StackPanel>("Skeleton").Visibility=Visibility.Collapsed;
        route++;
        generation++;
        filter.Stop();
        page = title;pageOffset=0;fetching=canAppend=false;feed=null;
        retryTimer.Stop();
        Get<Button>("Retry").Visibility=Visibility.Collapsed;
        rows.ItemsSource = null;
        status.Text = ""; status.Margin=new Thickness(0);
        changingQuery=true;
        if(title!="Search Spotify")q.Clear();
        changingQuery=false;
        Get<TextBox>("PlaylistName").Visibility=title=="Playlists"?Visibility.Visible:Visibility.Collapsed;
        Get<TextBox>("PlaylistName").Clear();
        q.Visibility = Visibility.Visible;
        Get<TextBlock>("Heading").Text = title; Get<WrapPanel>("Actions").Margin=new Thickness(0);
        Get<WrapPanel>("Actions").Children.Clear();
        Get<StackPanel>("OptionsList").Children.Clear(); Get<ScrollViewer>("Preferences").Visibility=title=="Settings"?Visibility.Visible:Visibility.Collapsed; if (PageHeader(title))
            return;
        if (IsLocal())
        {
            q.Visibility = Visibility.Visible;
            if (title == "Local music")
            {
                Action("Choose folder", async () =>
                {
                    using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
                    {
                        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                        {
                            data.Folder = dlg.SelectedPath;
                            library = new string[0];
                            Save();
                            await Show("Local music");
                        }
                    }
                });
                if (data.Folder != "")
                    Action("Rescan", () => Scan());
                if (player != local)
                    Action("Use local player", async () =>
                    {
                        if (player == spotify && spotify.Playing)
                            await spotify.Command("pause");
                        StopHost();
                        if(spotify.Sleeping)spotify.Clear();
                        player = local;
                    });
            }

            if (title != "Local music" && Source().Count == 0)
            {
                status.Text = "No tracks in " + title.ToLowerInvariant() + ".";
                return;
            }

            if (title == "Local music" && library.Length == 0 && data.Folder == "")
            {
                status.Text = "Choose a folder to add local tracks.";
                return;
            }

            Action("Shuffle", () => Shuffle(0));
            Action("Repeat · " + new[] { "Off", "All", "One" }[data.Repeat], () =>
            {
                data.Repeat = (data.Repeat + 1) % 3;
                Save();
                return Show(page);
            });
            Action("Smart shuffle", () => Shuffle(data.Gap));
            Action(title == "Favorites" ? "Unlike" : "Favorite", async () =>
            {
                foreach (var f in Selected())
                    if (title == "Favorites")
                        data.Likes.Remove(f);
                    else if (!data.Likes.Contains(f))
                        data.Likes.Add(f);
                Save();
                await Filter();
            });
            if (title == "Queue" || title.StartsWith("List / "))
                Action("Remove", async () =>
                {
                    foreach (var f in Selected())
                        Source().Remove(f);
                    Save();
                    await Filter();
                });
            else
                Action("Queue selected", () =>
                {
                    data.Queue = data.Queue.Union(Selected()).ToList();
                    Save();
                    status.Text = data.Queue.Count + " tracks in queue";
                    return Done();
                });
            foreach (var name in data.Lists.Keys)
                Action("+ " + name, () =>
                {
                    data.Lists[name] = data.Lists[name].Union(Selected()).ToList();
                    Save();
                    status.Text = "Saved to " + name;
                    return Done();
                });
            if (title == "Local music" && library.Length == 0 && data.Folder != "")
                await Scan(true);
            else
                await Filter();
            if (title == "Local music" && data.Folder == "" && library.Length == 0)
                status.Text = "Choose a music folder to build your local library. Files stay on this PC.";
            return;
        }

        if (title == "Playlists")
        {
            q.Visibility = Visibility.Visible;
            status.Text = "Enter a playlist name, then choose Create. Add selected files from Local music.";
            Action("Create", () =>
            {
                string name = Get<TextBox>("PlaylistName").Text.Trim();
                if (name.Length < 1 || name.Length > 48 || data.Lists.ContainsKey(name))
                    throw new Exception("Choose a unique name of 1–48 characters.");
                data.Lists.Add(name, new List<string>());
                Save();
                return Show(title);
            });
            rows.ItemsSource = data.Lists.Keys.Select((n,i) => new Row { Number=i+1, Label = n + "   ·   " + data.Lists[n].Count, Open = () => Show("List / " + n) }).ToList();
            return;
        }

        if (title == "Settings")
        {
            OptionGroup("Spotify account",connected?"Signed in":"Not connected"); Action(connected?"Open Spotify":"Connect", () => Show("Spotify Connect"));
            if(connected)Action("Edit access",async()=>{await Api.Login();StopHost();cache.Clear();accountEpoch++;spotify.Clear();collection=null;sync=DateTime.MinValue;await Show("Spotify Connect");});
            if (connected)
                Action("Sign out", () =>
                {
                    cache.Clear(); collection=null; accountEpoch++; StopHost();spotify.Clear(); Api.Logout();
                    connected = false;
                    player = local;
                    data.Client = "";
                    Save();
                    return Show(title);
                });
            OptionGroup("Sleep timer","Pause the current player");
            foreach(int minutes in new[]{15,30,60})Action(minutes+" min",()=>{SetSleep(minutes);return Done();});
            Action("Cancel",()=>{SetSleep(0);return Done();});
            OptionGroup("Library","Folders and local playlists"); Action("Local music",()=>Show("Local music"));
            OptionGroup("Theme",data.Theme); foreach (string theme in new[]
            {
                "Midnight",
                "OLED Black",
                "Graphite",
                "Arctic",
                "Amethyst",
                "Crimson"
            }

            )
                Action(theme, () =>
                {
                    data.Theme = theme;
                    Configure();
                    Save();
                    return Show(title);
                });
            OptionGroup("Gaming mode","Suspend artwork and automatic sync");Action(data.Gaming?"On":"Off",()=>{data.Gaming=!data.Gaming;Configure();Save();return Show(title);});OptionGroup("Motion","Short navigation transitions");Action(data.ReduceMotion?"Motion off":"Motion on",()=>{data.ReduceMotion=!data.ReduceMotion;Save();return Show("Settings");});Options();
            OptionGroup("Smart shuffle","Minimum tracks between artists");Action("Artist gap · " + data.Gap, () =>
            {
                data.Gap = data.Gap % 8 + 1;
                Save();
                return Show(title);
            });
            return;
        }

        if (title == "Spotify Connect")
        {
            Action("Reconnect", () =>
            {
                cache.Clear();collection=null;accountEpoch++;StopHost();spotify.Clear();player=local;connected=false;
                return Show(title);
            });
            Action("Refresh", () => {cache.Clear();sync=DateTime.MinValue;return Show(title);});
            Action(SpotifyLabel(), () =>
            {
                Link(spotify.Link ?? "https://open.spotify.com/");
                return Done();
            });
            Extra("Filter and sort loaded songs",()=>{ToggleFilter();return Done();});
            foreach (string mode in new[]
            {
                "off",
                "track",
                "context"
            }

            )
                Action("Repeat " + mode, async () =>
                {
                    await Api.Api("me/player/repeat?state=" + mode, "PUT");
                    status.Text = "Repeat requested · " + mode;
                });
            foreach (string mode in new[]
            {
                "true",
                "false"
            }

            )
                Action("Shuffle " + (mode == "true" ? "on" : "off"), async () =>
                {
                    await Api.Api("me/player/shuffle?state=" + mode, "PUT");
                    status.Text = "Shuffle requested";
                });
            Get<TextBlock>("Heading").Text="Liked songs";
            if(player==local&&local.FileName!=null){
                Extra("Use Spotify player",()=>RunTransport(async()=>{
                    await SyncPlayback();
                    await local.Command("pause");
                    player=spotify;
                }));
            }else player=spotify;
            int request=route;
            await Dispatcher.Yield(DispatcherPriority.Background);
            if(request!=route)return;
            var state=DateTime.UtcNow>=sync?RunFree(SyncPlayback):Done();
            await Task.WhenAll(state,LibraryPage(0));
            return;
        }

        if (title == "Search Spotify")
        {
            q.Visibility = Visibility.Visible;
            Get<TextBlock>("Heading").Text="Search results";
            status.Text = "Enter a track, artist, playlist or album.";
            return;
        }

        if(title=="Collection"&&collection!=null){
            var record=collection;
            Get<TextBlock>("Heading").Text=(string)record["name"];
            Action("Play",()=>RunTransport(()=>PlaySpotify(record,null,0)));
            Action(SpotifyLabel(),()=>{Link(SpotifyUrl(record));return Done();});
            await LibraryPage(0);
            return;
        }
        if(title=="My playlists")Extra("Refresh",()=>{cache.Clear();return Show(title);});
        if(title=="My playlists"||title=="Liked songs"){await LibraryPage(0);return;} if(title=="Devices"){
            var builtIn=Add(Get<WrapPanel>("Primary"),"Play on this PC",()=>RunTransport(SelectHost));
            builtIn.Background=(Brush)w.Resources["Raised"];
            builtIn.ToolTip="Play directly in hush with Spotify Premium";
            Action("Refresh",()=>Show(title));
        }
        string endpoint = title == "Devices" ? "me/player/devices" : title == "Spotify queue" ? "me/player/queue" : title == "Liked songs" ? "me/tracks?limit=20" : title == "Recently played" ? "me/player/recently-played?limit=20" : "me/playlists?limit=20";
        int current=route;
        Json d;
        try { d=await Api.Api(endpoint); }
        catch { if(route!=current)return; throw; }
        if(route!=current)return;
        Display(Items(d, title == "Devices" ? "devices" : title == "Spotify queue" ? "queue" : "items"));
    }

    readonly DispatcherTimer retryTimer=new DispatcherTimer();
    void UpdateRetry(){
        retryTimer.Stop();
        var button=Get<Button>("Retry");
        var remaining=Api.RetryAt-DateTime.UtcNow;
        button.IsEnabled=remaining<=TimeSpan.Zero;
        if(!button.IsEnabled){
            retryTimer.Interval=remaining;
            retryTimer.Start();
        }
    }
    bool fetching,canAppend;
    System.Collections.ObjectModel.ObservableCollection<Row> feed;
    async Task LibraryPage(int offset){
        if(fetching)return;
        fetching=true;canAppend=false;
        Get<Button>("Retry").Visibility=Visibility.Collapsed;
        bool playlists=page=="My playlists";
        int current=route;
        if(offset==0)Get<StackPanel>("Skeleton").Visibility=Visibility.Visible;
        string path=playlists?"me/playlists":"me/tracks";
        if(page=="Collection"){
            bool album=(string)collection["type"]=="album";
            path=(album?"albums/":"playlists/")+Uri.EscapeDataString((string)collection["id"])+(album?"/tracks":"/items");
        }
        string request=path+"?limit="+(path=="me/tracks"?50:20)+"&offset="+offset;
        try{
            var response=await Cached(request);
            if(current!=route)return;
            object raw;
            if(!response.TryGetValue("items",out raw)||!(raw is System.Collections.IList))
                throw new InvalidDataException("Spotify returned an incomplete list. Retry to load this page.");
            var records=(System.Collections.IList)raw;
            if(offset==0){feed=new System.Collections.ObjectModel.ObservableCollection<Row>();rows.ItemsSource=feed;}
            Display(records.Cast<object>().Select(x=>x as Json));
            pageOffset=offset+records.Count;
            canAppend=records.Count!=0&&response.ContainsKey("next")&&response["next"]!=null;
            int total=0;
            if(response.ContainsKey("total"))int.TryParse(Convert.ToString(response["total"]),out total);
            var summary=Get<TextBlock>("Summary");
            summary.Visibility=Visibility.Visible;
            summary.Text=total>0?total.ToString("N0")+(playlists?" playlists":" songs"):"No saved items";
            status.Text=rows.Items.Count==0?"No items to show.":"";
            if(Get<DockPanel>("Tools").IsVisible)ApplyFilter();
            if(offset==0&&rows.Items.Count>0)rows.ScrollIntoView(rows.Items[0]);
        }catch(Exception e){
            if(current!=route)return;
            cache.Remove(request);
            if(page=="Collection"&&e.Message.Contains("403")){
                status.Text="Spotify limits access to this track list. Choose Play to start the playlist.";
                return;
            }
            Get<Button>("Retry").Visibility=Visibility.Visible;
            UpdateRetry();
            status.Text=e.Message;
        }finally{
            if(current==route){
                fetching=false;
                Get<StackPanel>("Skeleton").Visibility=Visibility.Collapsed;
            }
        }
    }
    async Task Shuffle(int gap)
    {
        var files = rows.Items.Cast<Row>().Select(r => r.File).ToArray();
        if (files.Length == 0)
            return;
        data.Queue = (await Task.Run(() => Engine.Run(2, gap.ToString(), files))).ToList();
        Save();
        await Show("Queue");
        await Start(data.Queue[0]);
    }

    IEnumerable<Json> Items(Json d, string k)
    {
        return ((System.Collections.IEnumerable)d[k]).OfType<Json>();
    }

    async Task Search()
    {
        string term=q.Text.Trim();
        if(term.Length==0)return;
        int current=++route;
        status.Text="Searching…";
        Json d;
        try{d=await Cached("search?type=track,album,artist,playlist&limit=5&q="+Uri.EscapeDataString(term));}
        catch{if(current!=route||term!=q.Text.Trim())return;throw;}
        if(current==route && term==q.Text.Trim())
            Display(new[]{"tracks","albums","artists","playlists"}.Where(d.ContainsKey).SelectMany(k=>Items((Json)d[k],"items")));
    }

    Json collection;
    Func<string,Task> playOnDevice;
    string pendingSong;
    PlaybackHost host;
    void StopHost(){
        idleRelease.Stop();
        var previous=host;host=null;
        if(previous!=null){
            if(previous.Id!=null&&previous.Id==spotify.DeviceId)spotify.Clear();
            previous.Dispose();
        }
    }
    async Task<string> HostDevice(int initialVolume=35){
        if(host==null){
            var created=new PlaybackHost(Api,spotify.Sleeping?spotify.Volume??initialVolume:initialVolume);
            host=created;
            created.Lost+=error=>{
                w.Dispatcher.BeginInvoke(new Action(()=>{
                    if(created!=host)return;
                    StopHost();
                    if(player==spotify&&spotify.Device=="hush"){spotify.Clear();sync=DateTime.MinValue;Refresh();}
                    status.Text=error;
                }));
            };
        }
        var active=host;
        try{return await active.Start(handle);}
        catch{if(active==host)StopHost();throw;}
    }
    async Task SelectHost(){
        if(!Api.CanStream){
            await Api.Login();
            StopHost();cache.Clear();accountEpoch++;spotify.Clear();collection=null;
            sync=DateTime.MinValue;
            await Show("Spotify Connect");return;
        }
        int location=route,epoch=accountEpoch;
        status.Text="Connecting to hush…";
        var id=await HostDevice();
        if(epoch!=accountEpoch||location!=route)return;
        if(playOnDevice!=null){
            var start=playOnDevice;
            await start(id);
            if(start==playOnDevice){playOnDevice=null;pendingSong=null;status.Text="Playing on this PC.";}
        }else{
            await Api.Api("me/player","PUT",new{device_ids=new[]{id},play=spotify.Playing});
            spotify.Sleeping=false;
            if(epoch!=accountEpoch)return;
            await local.Command("pause");player=spotify;
            await Task.Delay(600);
            sync=DateTime.MinValue;
            if(location==route)await Show("Spotify Connect");
        }
    }
    void DeviceHint(){
        if(page!="Devices")return;
        var primary=Get<WrapPanel>("Primary");
        if(primary.Children.Count>0)((Button)primary.Children[0]).Content=Api.CanStream?"Play on this PC":"Enable hush playback";
        string name=pendingSong==null?null:pendingSong.Length>60?pendingSong.Substring(0,59)+"…":pendingSong;
        status.Text=rows.Items.Count==0
            ? (name==null?"":"Selected “"+name+"”. ")+(Api.CanStream?"Choose Play on this PC.":"Enable hush playback with your Spotify Premium account.")
            : name==null?"Select a device to transfer playback.":"Choose where to play “"+name+"”.";
    }
    static string SpotifyUrl(Json item){
        var links=item.ContainsKey("external_urls")?item["external_urls"] as Json:null;
        return links!=null&&links.ContainsKey("spotify")?links["spotify"] as string:null;
    }
    async Task PlaySpotify(Json item,Json context,int at,List<string> queue=null){
        int epoch=accountEpoch;
        bool song=(string)item["type"]=="track";
        if(!item.ContainsKey("uri")||item["uri"]==null)throw new Exception("This item is unavailable.");
        object body;
        if(context!=null)body=new {context_uri=context["uri"],offset=new {position=at}};
        else if(song&&queue!=null&&queue.Count>1&&at>=0)body=new {uris=queue.ToArray(),offset=new {position=at}};
        else if(song)body=new {uris=new[]{item["uri"]}};
        else body=new {context_uri=item["uri"]};
        int location=route;
        if(spotify.Sleeping){
            status.Text="Connecting to hush…";
            string id=await HostDevice();
            if(epoch==accountEpoch&&location==route)await StartRemote(item,context,body,id,epoch);
            return;
        }
        if(spotify.Device==null){
            await spotify.Sync();
            if(epoch!=accountEpoch||location!=route)return;
            if(spotify.Device==null&&Api.CanStream){
                status.Text="Connecting to hush…";
                string id=await HostDevice();
                if(epoch!=accountEpoch||location!=route)return;
                await StartRemote(item,context,body,id,epoch);
                return;
            }
            if(spotify.Device==null){
                var opening=Show("Devices");
                pendingSong=item["name"] as string;
                playOnDevice=id=>StartRemote(item,context,body,id,epoch);
                await opening;
                if(page=="Devices"&&epoch==accountEpoch)DeviceHint();
                return;
            }
        }
        try{await StartRemote(item,context,body,spotify.DeviceId,epoch);return;}
        catch(DeviceMissingException){
            if(location!=route||epoch!=accountEpoch)return;
            spotify.Clear();
            if(!Api.CanStream)throw;
            StopHost();
        }
        status.Text="Reconnecting to hush…";
        string replacement=await HostDevice();
        if(location==route&&epoch==accountEpoch)await StartRemote(item,context,body,replacement,epoch);
    }
    async Task StartRemote(Json item,Json context,object body,string device,int epoch){
        if(epoch!=accountEpoch)return;
        spotify.Invalidate();
        string target=string.IsNullOrEmpty(device)?"":"?device_id="+Uri.EscapeDataString(device);
        await Api.Api("me/player/play"+target,"PUT",body);
        if(epoch!=accountEpoch)return;
        await local.Command("pause");
        player=spotify;
        spotify.Invalidate();
        if(host!=null&&device==host.Id&&spotify.DeviceId!=device){
            spotify.Device="hush";spotify.DeviceId=device;spotify.CanVolume=true;if(!spotify.Sleeping)spotify.Volume=35;
        }
        spotify.Sleeping=false;
        spotify.CurrentUri=item.ContainsKey("uri")?item["uri"] as string:null;
        spotify.Playing=true;
        spotify.Position=0;
        spotify.Title=item["name"] as string;
        spotify.Link=SpotifyUrl(item);
        spotify.Duration=item.ContainsKey("duration_ms")?Convert.ToDouble(item["duration_ms"])/1000:0;
        spotify.Artist=item.ContainsKey("artists")?string.Join(", ",Items(item,"artists").Select(a=>a["name"])):(string)item["type"];
        var album=item.ContainsKey("album")?item["album"] as Json:context??item;
        var pictures=album!=null&&album.ContainsKey("images")?album["images"] as System.Collections.IList:null;
        spotify.Art=pictures!=null&&pictures.Count>0?(string)((Json)pictures[0])["url"]:null;
        sync=DateTime.UtcNow.AddSeconds(2);
        status.Text="";
    }
    void Display(IEnumerable<Json> items)
    {
        var list = new List<Row>();
        var context=page=="Collection"?collection:null;
        int position=pageOffset;
        foreach (var raw in items.Take(50))
        {
            int at=position++;
            if(raw==null)continue;
            var item=raw.ContainsKey("item")?raw["item"] as Json:raw.ContainsKey("track")?raw["track"] as Json:raw;
            if(item==null||!item.ContainsKey("type")||!item.ContainsKey("name"))continue;
            bool device = page == "Devices";
            string type = (string)item["type"];
            string link=device?null:SpotifyUrl(item);
            string label = item["name"] + "     ·     " + (item.ContainsKey("artists") ? string.Join(", ", Items(item, "artists").Select(a => a["name"])) : type);
            var album=item.ContainsKey("album")?item["album"] as Json:context!=null&&(string)context["type"]=="album"?context:item;
            string image=null;
            if(album!=null&&album.ContainsKey("images")){
                var pictures=album["images"] as System.Collections.IList;
                if(pictures!=null&&pictures.Count>0)image=(string)((Json)pictures[pictures.Count-1])["url"];
            }
            int ms=item.ContainsKey("duration_ms")?Convert.ToInt32(item["duration_ms"]):0;
            Row entryRow=null;
            entryRow=new Row { Uri=type=="track"&&item.ContainsKey("uri")?item["uri"] as string:null,Browse=type=="playlist"||type=="album"||type=="artist",Number=at+1, Song=item["name"] as string, Performer=device?(type+(Convert.ToBoolean(item["is_active"])?" · Active":Convert.ToBoolean(item["is_restricted"])?" · Restricted":" · Available")):item.ContainsKey("artists")?string.Join(", ", Items(item,"artists").Select(a=>a["name"])):type,
                Album=album!=null&&album!=item?album["name"] as string:null,Cover=image,Length=ms>0?(ms/60000)+":"+((ms/1000)%60).ToString("00"):null,Label = label, Link = link, Open = async () =>
            {
                if (device)
                {
                    if(item["id"]==null||Convert.ToBoolean(item["is_restricted"]))throw new Exception("Spotify cannot control this device.");
                    if(playOnDevice!=null){
                        var play=playOnDevice;
                        await play((string)item["id"]);
                        if(playOnDevice==play){
                            playOnDevice=null;pendingSong=null;
                            status.Text="Playing on "+item["name"]+".";
                        }
                        return;
                    }
                    await Api.Api("me/player", "PUT", new { device_ids = new[] { item["id"] },play=spotify.Playing });
                    if(host!=null&&host.Id!=(string)item["id"])StopHost();
                    sync=DateTime.MinValue;
                    await local.Command("pause");player=spotify;
                    await Show("Spotify Connect");
                    return;
                }

                if (type == "artist")
                {
                    Link(link);
                    return;
                }

                if(type=="playlist"||type=="album"){
                    collection=item;
                    await Show("Collection");
                    return;
                }
                if(context!=null||entryRow.Uri==null){
                    await PlaySpotify(item,context,at);
                    return;
                }
                // Use the view order at click time. Bound the payload even for a large library.
                int selected=rows.Items.IndexOf(entryRow);
                if(selected<0)return;
                var queue=new List<string>(50);
                for(int i=selected-1;i>=0&&queue.Count<5;i--){
                    var prior=(Row)rows.Items[i];
                    if(prior.Uri!=null)queue.Add(prior.Uri);
                }
                queue.Reverse();
                int offset=queue.Count;
                for(int i=selected;i<rows.Items.Count&&queue.Count<50;i++){
                    var next=(Row)rows.Items[i];
                    if(next.Uri!=null)queue.Add(next.Uri);
                }
                await PlaySpotify(item,null,offset,queue);
            } };
            list.Add(entryRow);
        }

        if(feed==null)rows.ItemsSource=list;
        else foreach(var entry in list)feed.Add(entry);
        if(list.Count>0&&pageOffset==0)Fade(rows);
        if(page=="Devices")DeviceHint();
        else status.Text=list.Count==0?"No results.":"";
        if (page != "Devices" && Get<WrapPanel>("Primary").Children.OfType<Button>().All(b => (string)b.Content != SpotifyLabel()))
        {
            Action(SpotifyLabel(), () =>
            {
                var r = rows.SelectedItem as Row;
                Link(r!=null?r.Link:spotify.Link??"https://open.spotify.com/");
                return Done();
            });
        }
    }

    int Tests()
    {
        if (!Task.Run(new Func<Task<bool>>(Connect.CheckCallback)).GetAwaiter().GetResult())return 10; if (!Task.Run(new Func<Task<bool>>(OfflineHandler.Verify)).GetAwaiter().GetResult())
            return 8;
        if (Valid(new[] { "red" }) || !Valid(palette))
            return 7;
        if (Connect.Code("GET /wrong?state=s&code=x HTTP/1.1", "s") != null || Connect.Code("GET /callback?state=s&code=x%2By HTTP/1.1", "s") != "x+y")
            return 9;
        if (Connect.Code("GET /callback?code=x&state=s HTTP/1.1", "s") != "x" || Connect.Code("GET /callback?code=x&state=a HTTP/1.1", "s") != null)
            return 1;
        if (Connect.Delay(null) != 30 || Connect.Delay(new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(12))) != 12)
            return 2;
        string tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".sqlite");
        try
        {
            using (var db = new Store(tmp))
                db.Replace("D", new[] { "α", "β", "α" });
            using (var db = new Store(tmp))
                if (db.Read("D").Length != 2 || db.Read("C").Length != 0)
                    return 5;
        }
        finally
        {
            File.Delete(tmp);
        }

        if (Engine.Run(1, "silnt", new[] { "silent.mp3" }).Single() != "silent.mp3")
            return 3;
        data.Queue.Add("track");
        if (json.Deserialize<State>(json.Serialize(data)).Queue.Single() != "track")
            return 4;
        foreach (var theme in new[]
        {
            "Graphite",
            "OLED Black",
            "Arctic",
            "Crimson",
            "Amethyst",
            "Midnight"
        }

        )
        {
            data.Theme = theme;
            Configure();
            w.Measure(new Size(900, 600));
        }

        return 0;
    }
}
