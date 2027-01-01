using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
partial class App
{
    [DllImport("user32")]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32")]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    IntPtr handle;
    void SetKeys(bool enable)
    {
        if (handle == IntPtr.Zero)
            return;
        for (int i = 1; i <= 3; i++)
            UnregisterHotKey(handle, i);
        if (enable)
        {
            uint[] keys =
            {
                0x25,
                0x20,
                0x27
            };
            for (int i = 0; i < 3; i++)
                if (!RegisterHotKey(handle, i + 1, 0x4003, keys[i]))
                {
                    SetKeys(false);
                    status.Text = "Ctrl+Alt shortcut already in use.";
                    return;
                }
        }

        data.Keys = enable;
    }

    IntPtr Message(IntPtr hwnd, int msg, IntPtr id, IntPtr param, ref bool handled)
    {
        if (msg == 0x312 && data.Keys)
        {
            handled = true;
            Send(id.ToInt32() == 1 ? "previous" : id.ToInt32() == 3 ? "next" : player.Playing ? "pause" : "play");
        }

        return IntPtr.Zero;
    }

    static bool Valid(string[] colors)
    {
        return colors != null && colors.Length == 6 && colors.All(x => x != null && Regex.IsMatch(x, @"\A#[0-9a-fA-F]{6}\z"));
    }

    string[] palette;
    void StyleOption(Button button,string title){
        button.Background=(Brush)w.Resources["Raised"];
        string[] names={"Midnight","OLED Black","Graphite","Arctic","Amethyst","Crimson"};
        int idx=Array.IndexOf(names,title);
        if(idx<0)return;
        var colors=new[]{"#9AA5FF","#000000","#646877","#E7EEFA","#9759CD","#CA3F5E"};
        button.ToolTip=title;System.Windows.Automation.AutomationProperties.SetName(button,title);
        button.Content=new System.Windows.Shapes.Ellipse{Width=24,Height=24,Fill=(Brush)new BrushConverter().ConvertFromString(colors[idx])};
        button.Padding=new Thickness(4);button.Background=Brushes.Transparent;
        if(title==data.Theme){button.BorderBrush=(Brush)w.Resources["Ink"];button.BorderThickness=new Thickness(1);}
    }
    WrapPanel optionPanel;
    void OptionGroup(string name,string detail){
        var row=new DockPanel{Margin=new Thickness(0,14,0,14)};
        optionPanel=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(optionPanel,Dock.Right);
        row.Children.Add(optionPanel);
        var label=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        label.Children.Add(new TextBlock{Text=name,FontWeight=FontWeights.SemiBold});
        label.Children.Add(new TextBlock{Text=detail,TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=(Brush)w.Resources["Muted"],Margin=new Thickness(0,4,8,0)});
        row.Children.Add(label);
        Get<StackPanel>("OptionsList").Children.Add(new Border{Child=row,BorderThickness=new Thickness(0,0,0,1),BorderBrush=(Brush)w.Resources["Line"]});
    }
    void Options()
    {
        OptionGroup("Global media keys","Ctrl + Alt + Left, Space or Right");
        Action(data.Keys ? "Disable global keys" : "Enable global keys", () =>
        {
            SetKeys(!data.Keys);
            Save();
            return Show("Settings");
        });
        OptionGroup("Theme file","Import or export a color palette");
        Action("Export theme", () =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "SILENT theme|*.json",
                FileName = "theme.json"
            };
            if (dialog.ShowDialog() == true)
                File.WriteAllText(dialog.FileName, json.Serialize(palette));
            return Done();
        });
        Action("Import theme", () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "SILENT theme|*.json"
            };
            if (dialog.ShowDialog() != true)
                return Done();
            if (new FileInfo(dialog.FileName).Length > 512)
                throw new Exception("Maximum theme size is 512 bytes.");
            var colors = json.Deserialize<string[]>(File.ReadAllText(dialog.FileName));
            if (!Valid(colors))
                throw new Exception("Expected six #RRGGBB colors.");
            data.Custom = colors;
            data.Theme = "Custom";
            Configure();
            Save();
            return Done();
        });
    }

    bool recovered, readOnlySettings;
    State Restore()
    {
        bool found=false;
        foreach(string candidate in new[]{path,path+".tmp",path+".bak"}){
            if(!File.Exists(candidate))continue;
            found=true;
            try {
                var s=json.Deserialize<State>(File.ReadAllText(candidate));
                if(s==null||s.Queue==null||s.History==null||s.Likes==null||s.Lists==null||
                    s.Lists.Values.Any(list=>list==null)||s.Repeat<0||s.Repeat>2||
                    s.Gap<1||s.Gap>8||s.Volume<0||s.Volume>100||s.Folder==null||s.Client==null)continue;
                recovered=candidate!=path;
                return s;
            }catch(Exception ex){
                if(ex is OutOfMemoryException)throw;
            }
        }
        readOnlySettings=found;
        return new State();
    }

    void WriteSettings()
    {
        if(readOnlySettings)return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string staging=path+(recovered?".repair":".tmp");
        File.WriteAllText(staging,json.Serialize(data));
        if(File.Exists(path))
            File.Replace(staging,path,recovered?path+".damaged-"+Guid.NewGuid():path+".bak");
        else File.Move(staging,path);
        recovered=false;
    }
}
