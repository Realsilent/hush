using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

partial class App
{
    bool lyricsOpen;
    string lyricKey;
    int activeLine=-2, lyricVersion;
    readonly List<int> times=new List<int>();
    readonly DispatcherTimer follow=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(160)};
    readonly DispatcherTimer resumeFollow=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
    readonly System.Windows.Media.Effects.BlurEffect dim=new System.Windows.Media.Effects.BlurEffect{Radius=1.5};
    void PauseFollow(){
        if(!lyricsOpen||times.Count==0)return;
        resumeFollow.Stop();resumeFollow.Start();
    }
    void VerseLayout(){
        if(!lyricsOpen)return;
        var lines=Get<StackPanel>("Verses");
        double space=Get<ScrollViewer>("VerseScroll").ActualHeight*.42;
        lines.Margin=new Thickness(48,space,48,space);
        lines.SetValue(TextBlock.FontSizeProperty,Math.Min(40,Math.Max(24,w.ActualWidth*.034)));
    }
    void StyleLine(Button line,bool active){
        bool lit=active||line.IsMouseOver||line.IsKeyboardFocusWithin;
        line.Foreground=(Brush)w.Resources[lit?"Ink":"Muted"];
        line.Effect=lit||data.Gaming?null:dim;
        if(lit)Fade(line);
    }
    void InitLyrics(){
        dim.Freeze();
        var scroll=Get<ScrollViewer>("VerseScroll");
        scroll.SizeChanged+=delegate{
            if(!lyricsOpen)return;
            VerseLayout();
            scroll.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{if(lyricsOpen)FollowLine(true);}));
        };
        scroll.PreviewMouseWheel+=delegate{PauseFollow();};
        scroll.PreviewTouchMove+=delegate{PauseFollow();};
        scroll.PreviewMouseDown+=delegate{PauseFollow();};
        scroll.PreviewKeyDown+=delegate{PauseFollow();};
        resumeFollow.Tick+=delegate{resumeFollow.Stop();FollowLine(true);};
        Get<Button>("Lyrics").Click+=delegate{ToggleLyrics();};
        Get<Button>("BackLyrics").Click+=delegate{CloseLyrics();};
        Get<Button>("LyricAction").Click+=delegate{
            var open=new Microsoft.Win32.OpenFileDialog{Filter="Timed lyrics (*.lrc)|*.lrc"};
            if(open.ShowDialog(w)==true)LoadLines(open.FileName);
        };
        follow.Tick+=delegate{FollowLine();};
        w.Closed+=delegate{follow.Stop();resumeFollow.Stop();filter.Stop();};
        w.StateChanged+=delegate{CheckLyrics();};
    }
    void ToggleLyrics(){
        if(player!=local)return;
        if(lyricsOpen){CloseLyrics();return;}
        lyricsOpen=true;
        var panel=Get<DockPanel>("LyricsPage");
        panel.Visibility=Visibility.Visible;
        var main=Get<DockPanel>("Root");
        main.IsEnabled=false;
        var shift=new TranslateTransform();panel.RenderTransform=shift;
        if(Motion){
            var anim=new DoubleAnimation(w.ActualWidth,0,TimeSpan.FromMilliseconds(230)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            anim.Completed+=delegate{if(lyricsOpen)main.Visibility=Visibility.Hidden;};
            shift.BeginAnimation(TranslateTransform.XProperty,anim);
        }else main.Visibility=Visibility.Hidden;
        CheckLyrics();Get<Button>("BackLyrics").Focus();
    }
    void CloseLyrics(){
        if(!lyricsOpen)return;
        resumeFollow.Stop();lyricsOpen=false;lyricVersion++;lyricKey=null;follow.Stop();
        Get<DockPanel>("LyricsPage").Visibility=Visibility.Collapsed;
        var main=Get<DockPanel>("Root");
        main.IsEnabled=true;main.Visibility=Visibility.Visible;Fade(main);
        times.Clear();Get<StackPanel>("Verses").Children.Clear();rows.Focus();
    }
    void CheckLyrics(){
        Get<Button>("Lyrics").Visibility=player==local&&!mini?Visibility.Visible:Visibility.Collapsed;
        if(!lyricsOpen)return;
        if(player!=local){CloseLyrics();return;}
        string key="file:"+local.FileName;
        if(key!=lyricKey){
            lyricKey=key;
            var title=Get<TextBlock>("LyricTitle");
            title.Text=Get<TextBlock>("Track").Text;title.ToolTip=title.Text;
            var action=Get<Button>("LyricAction");
            action.Content="Open .lrc";
            action.IsEnabled=local.FileName!=null;
            LoadLines(player==local?Path.ChangeExtension(local.FileName,".lrc"):null);
        }
        if(times.Count>0&&player.Playing&&!data.Gaming&&w.WindowState!=WindowState.Minimized)follow.Start();
        else follow.Stop();
        FollowLine();
    }
    async void LoadLines(string path){
        resumeFollow.Stop();
        int ticket=++lyricVersion;
        times.Clear();activeLine=-2;follow.Stop();
        var lines=Get<StackPanel>("Verses");lines.Children.Clear();
        Get<ScrollViewer>("VerseScroll").ScrollToTop();
        VerseLayout();
        var message=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=24,FontWeight=FontWeights.SemiBold};
        lines.Children.Add(message);
        if(path==null){message.Text="Play a local track to follow its lyrics.";return;}
        message.Text="Reading lyrics…";
        try{
            string original="";
            var parsed=await System.Threading.Tasks.Task.Run(()=>{
                if(!File.Exists(path))return new string[0];
                if(new FileInfo(path).Length>256*1024)throw new InvalidDataException();
                original=File.ReadAllText(path);return Engine.Run(4,"",new[]{original});
            });
            if(ticket!=lyricVersion)return;
            if(parsed.Length==0){
                string plain=original.Trim();
                message.Text=plain.Length==0?"No lyrics found. Open an .lrc file.":plain.Equals("[instrumental]",StringComparison.OrdinalIgnoreCase)?"Instrumental":"Unsynced lyrics\n\n"+plain;
                return;
            }
            lines.Children.Clear();
            foreach(var entry in parsed){
                int cut=entry.IndexOf('\t'),ms;
                if(cut<1||!int.TryParse(entry.Substring(0,cut),out ms))continue;
                times.Add(ms);
                var line=new Button{Content=new TextBlock{Text=entry.Substring(cut+1),TextWrapping=TextWrapping.Wrap},
                    FontSize=Math.Min(40,Math.Max(24,w.ActualWidth*.034)),FontWeight=FontWeights.Bold,HorizontalContentAlignment=HorizontalAlignment.Left,
                    Padding=new Thickness(12,12,12,12),Foreground=(Brush)w.Resources["Muted"]};
                int instant=ms,idx=times.Count-1;
                line.SetBinding(Control.FontSizeProperty,new System.Windows.Data.Binding{Source=lines,Path=new PropertyPath(TextBlock.FontSizeProperty)});
                line.MouseEnter+=delegate{StyleLine(line,idx==activeLine);};
                line.MouseLeave+=delegate{StyleLine(line,idx==activeLine);};
                line.IsKeyboardFocusWithinChanged+=delegate{StyleLine(line,idx==activeLine);};
                StyleLine(line,false);
                line.Click+=delegate{
                    if(player!=local||ticket!=lyricVersion)return;
                    resumeFollow.Stop();edits[1]++;pending[1]=false;
                    local.Audio.Position=TimeSpan.FromMilliseconds(instant);Refresh();
                };
                lines.Children.Add(line);
            }
            lines.UpdateLayout();CheckLyrics();
        }catch(Exception){if(ticket==lyricVersion)message.Text="Unable to read this .lrc file.";}
    }
    void FollowLine(bool force=false){
        if(times.Count==0||player!=local||w.WindowState==WindowState.Minimized)return;
        int index=times.BinarySearch((int)(player.Position*1000));
        if(index<0)index=~index-1;
        if(!force&&activeLine==index)return;
        var lines=Get<StackPanel>("Verses");
        if(activeLine>=0)StyleLine((Button)lines.Children[activeLine],false);
        activeLine=index;
        var scroll=Get<ScrollViewer>("VerseScroll");
        if(index<0){scroll.ScrollToTop();return;}
        var current=(Button)lines.Children[index];
        StyleLine(current,true);
        if(resumeFollow.IsEnabled)return;
        double from=scroll.VerticalOffset;
        double dest=Math.Max(0,Math.Min(scroll.ScrollableHeight,current.TranslatePoint(new Point(),lines).Y+lines.Margin.Top-(scroll.ViewportHeight-current.ActualHeight)*.5));
        scroll.ScrollToVerticalOffset(dest);
        var shift=new TranslateTransform();lines.RenderTransform=shift;
        if(!force&&Motion&&Math.Abs(dest-from)<scroll.ViewportHeight)
            shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(dest-from,0,TimeSpan.FromMilliseconds(320)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
}
