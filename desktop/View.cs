using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

partial class App
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    void Caption(){
        if(handle==IntPtr.Zero||mini||SystemParameters.HighContrast)return;
        int dark=1;
        DwmSetWindowAttribute(handle,20,ref dark,4);
        foreach(int attribute in new[]{35,36}){
            var color=((SolidColorBrush)w.Resources[attribute==35?"Bg":"Ink"]).Color;
            int rgb=color.R|(color.G<<8)|(color.B<<16);
            DwmSetWindowAttribute(handle,attribute,ref rgb,4);
        }
    }
    [DllImport("silent_engine")]
    static extern int player_width(int width, int height);
    [DllImport("silent_engine",CallingConvention=CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool transport_mask(uint icon,[Out] byte[] output,UIntPtr size);
    readonly Brush[] masks=new Brush[5];
    System.Windows.Shapes.Rectangle playGlyph;
    void BuildTransport(){
        for(uint icon=0;icon<5;icon++){
            var pixels=new byte[48*48];
            if(!transport_mask(icon,pixels,(UIntPtr)pixels.Length))throw new InvalidOperationException("Transport renderer mismatch.");
            
            var alpha=new byte[48*48*4];
            for(int i=0;i<pixels.Length;i++)alpha[i*4+3]=pixels[i];
            var bitmap=BitmapSource.Create(48,48,192,192,PixelFormats.Pbgra32,null,alpha,192);
            masks[icon]=new ImageBrush(bitmap);
            masks[icon].Freeze();
        }
        int index=0;
        foreach(var name in new[]{"Play","Prev","Next","Mini"}){
            var button=Get<Button>(name);
            var glyph=new System.Windows.Shapes.Rectangle{Width=24,Height=24,OpacityMask=masks[index]};
            glyph.SetBinding(System.Windows.Shapes.Shape.FillProperty,new System.Windows.Data.Binding("Foreground"){Source=button});
            button.Content=glyph;
            System.Windows.Automation.AutomationProperties.SetName(button,button.ToolTip.ToString());
            if(index==0){playGlyph=glyph;index++;}
            index++;
        }
    }
    bool connected;
    string artPath;
    readonly GradientStop tint=new GradientStop();
    readonly GradientStop baseStop=new GradientStop{Offset=.70};
    uint albumColor=0x191414;
    int colorRevision;
    readonly System.Windows.Threading.DispatcherTimer tintTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(630)};
    LinearGradientBrush gradient;
    void PlayerBackground(Brush fill){
        Get<Border>("Player").Background=fill;
        Get<DockPanel>("LyricsPage").Background=fill;
    }
    void CacheTint(int revision){
        if(revision!=colorRevision)return;
        tint.BeginAnimation(GradientStop.ColorProperty,null);
        if(artPath==null||data.Gaming){PlayerBackground(gradient);return;}
        // Rasterize only the two color stops. Artwork remains an independent Image.
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen())dc.DrawRectangle(gradient,null,new Rect(0,0,4,512));
        var strip=new RenderTargetBitmap(4,512,96,96,PixelFormats.Pbgra32);
        strip.Render(drawing);strip.Freeze();
        var fill=new ImageBrush(strip){Stretch=Stretch.Fill};
        fill.Freeze();PlayerBackground(fill);
    }
    [DllImport("silent_engine")] static extern uint cover_color(byte[] sample,UIntPtr len);
    void Tint(uint rgb){
        albumColor=rgb;
        var bg=((SolidColorBrush)w.Resources["Bg"]).Color;
        baseStop.Color=bg;
        Color to=Color.FromRgb((byte)((bg.R*84+16*((rgb>>16)&255))/100),
            (byte)((bg.G*84+16*((rgb>>8)&255))/100),(byte)((bg.B*84+16*(rgb&255))/100));
        Color from=tint.Color;
        tint.BeginAnimation(GradientStop.ColorProperty,null);
        tint.Color=to;
        tintTimer.Stop();
        int revision=++colorRevision;
        if(from.A!=0&&from!=to&&Motion){
            PlayerBackground(gradient);
            var fade=new ColorAnimation(from,to,TimeSpan.FromMilliseconds(600)){FillBehavior=FillBehavior.Stop};
            tintTimer.Start();
            tint.BeginAnimation(GradientStop.ColorProperty,fade);
        }else CacheTint(revision);
    }
    void ArtReady(BitmapSource source){
        if(Get<Image>("Art").Source!=source)return;
        try{
            int w0=source.PixelWidth,h0=source.PixelHeight;
            var scaled=new TransformedBitmap(source,new ScaleTransform(32.0/w0,32.0/h0));
            var bgra=new FormatConvertedBitmap(scaled,PixelFormats.Bgra32,null,0);
            var bytes=new byte[4096];
            bgra.CopyPixels(bytes,128,0);
            Tint(cover_color(bytes,(UIntPtr)4096));
            Get<Viewbox>("EmptyArt").Visibility=Visibility.Collapsed;
        }catch(Exception){Tint(0x191414);}
    }
    void ArtFailed(BitmapSource source){
        if(Get<Image>("Art").Source!=source)return;
        Get<Image>("Art").Source=null;
        Get<Viewbox>("EmptyArt").Visibility=Visibility.Visible;
        Tint(0x191414);
    }
    void LoadBrand(){
        if(Get<Image>("Attribution").Source!=null)return;
        using(var img=typeof(App).Assembly.GetManifestResourceStream("spotify.png")){
            var logo=new BitmapImage();
            logo.BeginInit();logo.CacheOption=BitmapCacheOption.OnLoad;logo.DecodePixelWidth=240;logo.StreamSource=img;logo.EndInit();logo.Freeze();
            Get<Image>("Attribution").Source=logo;
        }
    }
    void AnimateQuiet(){
        if(!Motion)return;
        var mark=Get<System.Windows.Shapes.Path>("BrandMark");
        var rest=(Geometry)w.Resources["QuietMark"];
        if(mark.Data!=rest)return;
        var frames=Enumerable.Range(0,4).Select(i=>(PointCollection)w.Resources["Wave"+i]).ToArray();
        var figure=new PathFigure{IsFilled=false};
        var geometry=new PathGeometry();
        geometry.Figures.Add(figure);
        mark.Data=geometry;
        // Each SVG frame contains the same start point and five cubic segments.
        // Use WPF's animation clock, with no frame callbacks or idle timer.
        var times=new[]{0,480,960,1600};
        Action<Animatable,DependencyProperty,int> animate=(target,property,index)=>{
            var motion=new PointAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            for(int i=0;i<frames.Length;i++){
                motion.KeyFrames.Add(new SplinePointKeyFrame(frames[i][index],
                    KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(times[i])),new KeySpline(.65,0,.35,1)));
            }
            target.SetValue(property,frames[3][index]);
            if(index==0)motion.Completed+=delegate{mark.Data=rest;};
            target.BeginAnimation(property,motion);
        };
        animate(figure,PathFigure.StartPointProperty,0);
        for(int i=1;i<16;i+=3){
            var curve=new BezierSegment();
            figure.Segments.Add(curve);
            animate(curve,BezierSegment.Point1Property,i);
            animate(curve,BezierSegment.Point2Property,i+1);
            animate(curve,BezierSegment.Point3Property,i+2);
        }
    }
    void InitView(bool test)
    {
        var logo=Get<System.Windows.Shapes.Path>("BrandMark").Data;
        if(!logo.IsFrozen)logo.Freeze();
        Get<Viewbox>("Brand").MouseEnter+=delegate{AnimateQuiet();};
        tintTimer.Tick+=delegate{tintTimer.Stop();CacheTint(colorRevision);};
        w.Closed+=delegate{tintTimer.Stop();};
        gradient=new LinearGradientBrush{StartPoint=new Point(0,1),EndPoint=new Point(0,0)};
        gradient.GradientStops.Add(tint);gradient.GradientStops.Add(baseStop);
        Get<Border>("Player").Background=gradient;
        Get<DockPanel>("LyricsPage").Background=gradient;
        BuildTransport(); string id = data.Client, savedId=null;
        if (!test)
        {
            string session = Vault.Read();
            if (session != null && session.IndexOf('|') == 32)
            {
                savedId=id=session.Substring(0,32);
            }

            if (string.IsNullOrWhiteSpace(id))
                id = Environment.GetEnvironmentVariable("HUSH_SPOTIFY_CLIENT_ID") ?? "";
        }

        using(var resource=typeof(App).Assembly.GetManifestResourceStream("spotify.public"))
            if(resource!=null) using(var reader=new StreamReader(resource)) id=reader.ReadToEnd().Trim();
        connected=savedId!=null&&savedId==id;
        Api.Id=id;

        Hook("Endpoint",()=>{if(mini)ToggleMini();return Show("Devices");});
        Hook("QueueLink",()=>Show(player==local?"Queue":"Spotify queue"));
        Get<Button>("SettingsLink").Click+=async delegate{await RunFree(()=>Show("Settings"));};
        Get<Button>("SearchLink").Click+=delegate{FocusSearch();};
        Get<Grid>("SearchLayer").MouseLeftButtonDown+=(sender,e)=>{if(e.OriginalSource==sender)HideSearch();};
        rows.SizeChanged+=delegate{ColumnLabels();};
        Get<TextBlock>("Artist").MouseLeftButtonUp+=async delegate{
            if(player!=spotify||spotify.Device!=null)return;
            if(mini)ToggleMini();
            await RunFree(()=>Show("Devices"));
        };
        var more=Get<Button>("More");
        more.Click+=delegate{more.ContextMenu.PlacementTarget=more;more.ContextMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;more.ContextMenu.IsOpen=true;};
        var cancel = Get<Button>("CancelLogin");
        cancel.Click += delegate
        {
            if (Api.CancelLogin != null)
                Api.CancelLogin();
        };
        Hook("SignIn", async () =>
        {
            if (Api.Id.Length != 32)
            {
                status.Text = "Download the Windows preview from github.com/Realsilent/hush/releases to sign in.";
                return;
            }

            
            data.Client = Api.Id;
            Save();
            status.Text = "Waiting for Spotify in your browser…";
            var b = Get<Button>("SignIn");
            b.IsEnabled = false;
            cancel.Visibility = Visibility.Visible;
            try
            {
                await Api.Login();
                connected = true;
                Save();
                await Show("Spotify Connect");
            }
            finally
            {
                cancel.Visibility = Visibility.Collapsed;
                b.IsEnabled = true;
            }
        });
        w.SizeChanged += delegate
        {
            Layout();
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Deck {public int Width,Inset,Art,Play,Gap,Title;}
    [DllImport("silent_engine")] static extern Deck deck_layout(int width,int height);
    void Layout()
    {
        var scene=deck_layout(mini?0:(int)w.ActualWidth,(int)w.ActualHeight);
        int width=scene.Width;
        var panel = Get<Border>("Player");
        bool compact = width == 0;
        bool slim=w.ActualWidth<1000;
        var bar=Get<Border>("Sidebar");
        bar.Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        bar.Width=slim?64:184;
        Get<Viewbox>("Wordmark").Visibility=slim?Visibility.Collapsed:Visibility.Visible;
        foreach(var b in Get<WrapPanel>("Nav").Children.OfType<Button>())StyleNav(b,slim);
        StyleNav(Get<Button>("SettingsLink"),slim);
        Get<Button>("QueueLink").Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        Get<Button>("Endpoint").Visibility=!mini||player==spotify?Visibility.Visible:Visibility.Collapsed;
        Get<DockPanel>("Deck").VerticalAlignment=compact?VerticalAlignment.Center:VerticalAlignment.Top;
        Get<DockPanel>("Deck").Height=compact?double.NaN:scene.Art+252;
        Get<TextBlock>("Track").TextWrapping=compact?TextWrapping.NoWrap:TextWrapping.Wrap;
        DockPanel.SetDock(panel, compact ? Dock.Bottom : Dock.Right);
        panel.Width = compact ? double.NaN : width;
        panel.VerticalAlignment=mini?VerticalAlignment.Center:VerticalAlignment.Stretch;
        panel.Padding = mini?new Thickness(12,16,12,16):compact ? new Thickness(12, 4, 12, 4) : new Thickness(scene.Inset);
        panel.BorderThickness = mini?new Thickness(0):compact ? new Thickness(0, 1, 0, 0) : new Thickness(1, 0, 0, 0);
        Get<StackPanel>("Details").VerticalAlignment=mini?VerticalAlignment.Center:VerticalAlignment.Top;
        Get<StackPanel>("ArtArea").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Get<Border>("Sleeve").Width=Get<Border>("Sleeve").Height=scene.Art;
        Get<Image>("Art").Clip = new RectangleGeometry(new Rect(0, 0, scene.Art, scene.Art), 8, 8);
        DockPanel.SetDock(Get<StackPanel>("Transport"), compact ? Dock.Right : Dock.Bottom);
        var play=Get<Button>("Play");play.Width=play.Height=scene.Play;play.Margin=new Thickness(scene.Gap,0,scene.Gap,0);
        Get<StackPanel>("Transport").Margin=compact?new Thickness(8,0,0,0):new Thickness(0);
        Get<TextBlock>("Artist").Margin=new Thickness(0,4,0,compact?4:16);
        Get<StackPanel>("Details").Margin=compact?new Thickness(4,mini?0:8,4,0):new Thickness(0,16,0,0);
        Get<TextBlock>("Track").FontSize=scene.Title;Get<TextBlock>("Track").LineHeight=compact?21:30;Get<TextBlock>("Track").LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
        var content=w.ActualWidth-width-bar.Width;
        ColumnLabels();
        Get<TextBlock>("Heading").FontSize=24;
        Get<TextBlock>("Hint").Margin=new Thickness(8,0,0,0);
        Get<Grid>("Body").Margin=new Thickness(content<500?16:24,0,content<500?16:24,8);
    }

    void ColumnLabels(){
        double width=rows.ActualWidth-26;
        var label=Get<TextBlock>("AlbumColumn");
        label.Visibility=w.ActualWidth>=1000&&width>=400?Visibility.Visible:Visibility.Hidden;
        label.Margin=new Thickness(104+Math.Max(0,width-144)*2/3,6,0,0);
        TrackView.Update(player!=null&&player.Playing?(player==local?local.FileName:spotify.Link):null,data.Gaming);
    }
    void StyleNav(Button button,bool slim){
        if(button.Tag is bool&&(bool)button.Tag==slim)return;
        button.Tag=slim;
        var label=button.ToolTip as string;
        string icon=label=="Settings"?"\uE713":label=="Playlists"?"\uE8FD":label=="Recent"?"\uE81C":"\uEB51";
        button.Width=slim?44:164;button.Height=44;
        button.HorizontalContentAlignment=slim?HorizontalAlignment.Center:HorizontalAlignment.Left;
        var panel=new StackPanel{Orientation=Orientation.Horizontal};
        panel.Children.Add(new TextBlock{FontFamily=new FontFamily("Segoe MDL2 Assets"),Text=icon,FontSize=16,VerticalAlignment=VerticalAlignment.Center});
        if(!slim)panel.Children.Add(new TextBlock{Text=label,Margin=new Thickness(12,0,0,0)});
        button.Content=panel;
    }
    void Hint()
    {
        Get<TextBlock>("Hint").Text = q.Text != "" ? "" : IsLocal()||!connected ? "Find local music" : "Search Spotify    Ctrl+K";
    }

    bool PageHeader(string title)
    {
        bool remote = !IsLocal() && title != "Playlists" && title != "Settings";
        bool login = remote && !connected;
        var model=Engine.Run(3,title);
        Get<DockPanel>("Head").Visibility=login?Visibility.Collapsed:Visibility.Visible;
        Get<TextBlock>("Summary").Visibility=Visibility.Collapsed;
        Get<WrapPanel>("Primary").Children.Clear();
        var more=Get<Button>("More");more.Visibility=login||title=="Settings"?Visibility.Collapsed:Visibility.Visible;
        more.ContextMenu=PopupMenu(more);
        
        var nav=Get<WrapPanel>("Nav");
        int index=0;
        foreach(var label in new[]{"Liked songs","Playlists","Recent"}){
            string destination=label=="Liked songs"?"Spotify Connect":label=="Playlists"?"My playlists":"Recently played";
            if(index==nav.Children.Count){
                var added=Add(nav,label,()=>Show(destination));
                added.ToolTip=label;
                System.Windows.Automation.AutomationProperties.SetName(added,label);
            }
            var button=(Button)nav.Children[index++];
            bool selected=title==destination||(title=="Collection"&&label=="Playlists");
            button.Foreground=(Brush)w.Resources[selected?"Ink":"Muted"];
            button.Background=selected?(Brush)w.Resources["Raised"]:Brushes.Transparent;
            button.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
            StyleNav(button,w.ActualWidth<1000);
        }
        Get<Button>("SettingsLink").Background=title=="Settings"?(Brush)w.Resources["Raised"]:Brushes.Transparent;
        if(remote)LoadBrand();
        Get<Image>("Attribution").Visibility=remote?Visibility.Visible:Visibility.Collapsed;
        Get<Grid>("Columns").Visibility=login||title=="Settings"||title=="Devices"||title=="My playlists"||title=="Playlists"?Visibility.Collapsed:Visibility.Visible;
        if(!remote&&title!="Settings")foreach(string item in model.Skip(4))Extra(item,()=>Show(item));
        if(remote&&!login)Extra("Local music",()=>Show("Local music"));
        if(!remote&&title!="Settings")Extra("Local music",()=>Show("Local music"));
         if(!data.Gaming&&!data.ReduceMotion&&SystemParameters.ClientAreaAnimation&&w.IsActive&&w.WindowState!=WindowState.Minimized){
            var target=login?(UIElement)Get<StackPanel>("Login"):Get<TextBlock>("Heading");
            var fade=new System.Windows.Media.Animation.DoubleAnimation(.72,1,TimeSpan.FromMilliseconds(105)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop};
            target.BeginAnimation(UIElement.OpacityProperty,fade);
        }
        Get<StackPanel>("Login").Visibility = login ? Visibility.Visible : Visibility.Collapsed;
        Get<TextBlock>("Heading").Visibility = login ? Visibility.Collapsed : Visibility.Visible;
        
        Hint();
        if (remote && !login)
            status.Text = "Loading from Spotify…";
        return login;
    }

    void Advance()
    {
        try
        {
            local.Command("next").GetAwaiter().GetResult();
            Save();
            Refresh();
        }
        catch (Exception ex)
        {
            status.Text = ex.Message;
        }
    }

    void UpdatePlayer()
    {
        
        TrackView.Animate=Motion;
        TrackView.Update(player.Playing?(player==local?local.FileName:spotify.Link):null,data.Gaming);
        string title = player.Title ?? "Spotify";
        var r = new Row
        {
            Label = title,
            File = player == local ? local.FileName : null
        };
        Get<TextBlock>("Track").Foreground = (Brush)w.Resources[player.Playing ? "Accent" : "Ink"];
        if(Get<TextBlock>("Track").Text!=(player==spotify?title:local.FileName==null?"Nothing playing":r.Name))Fade(Get<StackPanel>("Details"));
        Get<TextBlock>("Track").Text = player == spotify?title:local.FileName == null ? "Nothing playing" : r.Name;
        Get<TextBlock>("Artist").Cursor=player==spotify&&spotify.Device==null?System.Windows.Input.Cursors.Hand:null;
        Get<TextBlock>("Artist").Text = player == local ? (r.By == "" ? "Local music" : r.By) : spotify.Artist??(spotify.Device==null?(Api.CanStream?"Select a song to play on this PC":"Choose a Spotify device"):"Spotify");
        var endpoint=Get<Button>("Endpoint");endpoint.Visibility=!mini||player==spotify?Visibility.Visible:Visibility.Collapsed;endpoint.ToolTip=spotify.Device??"Devices";bool ready = player == spotify ? spotify.Device!=null : local.FileName != null || data.Queue.Count > 0;
        foreach (string key in new[]
        {
            "Play",
            "Prev",
            "Next"
        }

        )
            Get<Button>(key).IsEnabled = ready;
        Get<Slider>("Seek").IsEnabled = player.Duration > 0;
        string path = data.Gaming ? null : player == local ? local.FileName : spotify.Art;
        if (path == artPath)
            return;
        artPath = path;
        var art = Get<Image>("Art");
        art.Source = null;
        Get<Viewbox>("EmptyArt").Visibility = Visibility.Visible;
        if (path == null || data.Gaming){Tint(0x191414);return;}
        try
        {
            if (player == local)
            {
                path = Path.Combine(Path.GetDirectoryName(path), "cover.jpg");
                if (!File.Exists(path)){
                        Get<Viewbox>("EmptyArt").Visibility=Visibility.Collapsed;
                        art.Source=TrackView.Tile(r.Name,true);ArtReady((BitmapSource)art.Source);return;
                    }
            }
            else if (!path.StartsWith("https://i.scdn.co/", StringComparison.Ordinal))
                return;
            var image = new BitmapImage();
            image.BeginInit();
            image.DecodePixelWidth = 384;
            image.UriSource = new Uri(path);
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.EndInit();
            art.Source=image;
            if(image.IsDownloading){
                image.DownloadCompleted+=delegate{ArtReady(image);};
                image.DownloadFailed+=delegate{ArtFailed(image);};
                image.DecodeFailed+=delegate{ArtFailed(image);};
            }else ArtReady(image);
            
        }
        catch (Exception)
        {
            Tint(0x191414);status.Text = "Artwork unavailable.";
        }
    }

    string SpotifyLabel()
    {
        using (var k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey("spotify"))
            return k == null ? "Get Spotify Free" : "Open Spotify";
    }
}
