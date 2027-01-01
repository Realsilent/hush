using System;
using System.Linq;
using System.Text;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Threading.Tasks;
using Json = System.Collections.Generic.Dictionary<string, object>;

static class Engine
{
    [DllImport("silent_engine", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr engine(uint op, byte[] b, UIntPtr len, ulong seed);
    [DllImport("silent_engine", CallingConvention = CallingConvention.Cdecl)]
    static extern void release(IntPtr p);
    static string[] Scan(string folder)
    {
        var pending = new Stack<string>();
        pending.Push(folder);
        var files = new List<string>();
        int errors = 0;
        var allowed = new HashSet<string>(new[] { ".mp3", ".wav", ".m4a", ".aac", ".flac", ".wma" }, StringComparer.OrdinalIgnoreCase);
        while (pending.Count > 0)
        {
            try
            {
                foreach (var entry in new DirectoryInfo(pending.Pop()).EnumerateFileSystemInfos())
                {
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                        continue;
                    if (entry is DirectoryInfo)
                        pending.Push(entry.FullName);
                    else if (allowed.Contains(entry.Extension))
                        files.Add(entry.FullName);
                }
            }
            catch (IOException)
            {
                errors++;
            }
            catch (UnauthorizedAccessException)
            {
                errors++;
            }
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        files.Insert(0, errors.ToString());
        return files.ToArray();
    }

    public static string[] Run(uint op, string arg, IEnumerable<string> list = null)
    {
        if (op == 0)
            return Scan(arg);
        var b = Encoding.UTF8.GetBytes(arg + "\n" + (list == null ? "" : string.Join("\n", list)));
        var p = engine(op, b, (UIntPtr)b.Length, BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0));
        try
        {
            int n = 0;
            while (Marshal.ReadByte(p, n) != 0)
                n++;
            var bytes = new byte[n];
            Marshal.Copy(p, bytes, 0, n);
            return Encoding.UTF8.GetString(bytes).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        }
        finally
        {
            release(p);
        }
    }
}

class State
{
    public string Folder = "", Client = "", Theme = "Midnight";
    public int Volume = 55, Gap = 3;
    public bool ReduceMotion; public bool Gaming, Keys;
    public string[] Custom;
    public int Repeat;
    public List<string> Queue = new List<string>(), Likes = new List<string>(), History = new List<string>();
    public Dictionary<string, List<string>> Lists = new Dictionary<string, List<string>>();
}

interface IPlayer
{
    Task Command(string command, int value = 0);
    bool Playing { get; }

    string Title { get; }

    double Position { get; }

    double Duration { get; }
}

class Local : IPlayer
{
    public MediaPlayer Audio;
    public Action Initialize;
    public State Data;
    public string FileName;
    public bool Playing { get; set; }

    public string Title
    {
        get
        {
            return Path.GetFileNameWithoutExtension(FileName) ?? "Select a local file";
        }
    }

    public double Position
    {
        get
        {
            return Audio==null?0:Audio.Position.TotalSeconds;
        }
    }

    public double Duration
    {
        get
        {
            return Audio!=null&&Audio.NaturalDuration.HasTimeSpan ? Audio.NaturalDuration.TimeSpan.TotalSeconds : 0;
        }
    }

    public void Start(string file)
    {
        if (!File.Exists(file))
            throw new Exception("File unavailable. Rescan your folder.");
        var source=new Uri(file);
        // A decoder may still have events queued when a different file opens.
        var previous=Audio;
        Audio=new MediaPlayer();
        if(previous!=null)previous.Close();
        Initialize();
        Audio.Open(source);
        FileName = file;
        Audio.Play();
        Playing = true;
        Data.History.Remove(file);
        Data.History.Insert(0, file);
        if (Data.History.Count > 200)
            Data.History.RemoveAt(200);
    }

    public Task Command(string command, int value = 0)
    {
        switch (command)
        {
            case "pause":
                if(Audio!=null)Audio.Pause();
                Playing = false;
                break;
            case "play":
                if (FileName == null)
                    goto case "next";
                Audio.Play();
                Playing = true;
                break;
            case "next":
            case "previous":
                int n = Data.Queue.Count;
                if (n == 0)
                    throw new Exception("Select a file in Local music first.");
                int idx = Data.Queue.IndexOf(FileName);
                Start(Data.Queue[idx < 0 ? 0 : (idx + n + (command == "next" ? 1 : -1)) % n]);
                break;
            case "volume":
                Data.Volume=value;
                if(Audio!=null)Audio.Volume = value / 100.0;
                break;
            case "seek":
                if(Audio!=null)Audio.Position = TimeSpan.FromSeconds(value);
                break;
        }

        return Task.FromResult(0);
    }
}

class Remote : IPlayer
{
    public Connect Client = new Connect();
    public bool Playing { get; set; }
    public string Title { get; set; }
    double measured; readonly System.Diagnostics.Stopwatch elapsed=new System.Diagnostics.Stopwatch(); public double Position { get{return Math.Min(Duration,measured+(Playing?elapsed.Elapsed.TotalSeconds:0));} set{measured=value;elapsed.Restart();} }
    public double Duration { get; set; }

    public int? Volume;
    public bool Sleeping;
    public string CurrentUri;
    public string Link, Art, Artist, Device, DeviceId; public bool CanVolume,Shuffle; public string RepeatMode="off";
    int revision;
    DateTime volumeUntil;
    string volumeDevice;
    int desired;
    public void KeepVolume(int value){
        desired=value;volumeDevice=DeviceId;
        volumeUntil=DateTime.UtcNow.AddSeconds(4);
    }
    public void Invalidate(){revision++;}
    public async Task Sync()
    {
        int ticket=++revision;
        Json d;
        try { d=await Client.Api("me/player"); }
        catch { if(ticket!=revision)return; throw; }
        if(ticket!=revision)return;
        Clear();
        LoadState(d);
    }
    public void Clear(){
        Invalidate();
        Sleeping=false;CurrentUri=null;
        DeviceId=null;CanVolume=false;Shuffle=false;RepeatMode="off";Device=null;Title = "Nothing playing";
        Playing = false;
        Position = Duration = 0;
        Link = null;
        Art = null; Artist=null;
        Volume = null;
    }
    void LoadState(Json d){
        if (!d.ContainsKey("device")||!(d["device"] is Json))
            return;
        var dev = (Json)d["device"];
        Device=(string)dev["name"]; DeviceId=dev["id"] as string;CanVolume=!(bool)dev["is_restricted"]&&(!dev.ContainsKey("supports_volume")||dev["supports_volume"] is bool&&(bool)dev["supports_volume"]);
        Volume = dev["volume_percent"] as int?;
        if(volumeDevice==DeviceId&&CanVolume&&DateTime.UtcNow<volumeUntil)Volume=desired;
        Shuffle=d.ContainsKey("shuffle_state")&&Convert.ToBoolean(d["shuffle_state"]);
        RepeatMode=d.ContainsKey("repeat_state")?(string)d["repeat_state"]:"off";
        Playing = (bool)d["is_playing"];
        var item = d["item"] as Json;
        if (item == null)
            return;
        Artist=item.ContainsKey("artists")?string.Join(", ",((System.Collections.IEnumerable)item["artists"]).OfType<Json>().Select(a=>a["name"])):Title;
        CurrentUri=item.ContainsKey("uri")?item["uri"] as string:null;
        Title = item["name"] as string;
        if (item.ContainsKey("album"))
        {
            var album = item["album"] as Json;
            if (album != null && album.ContainsKey("images"))
            {
                var images = album["images"] as System.Collections.IList;
                if (images != null && images.Count > 0)
                    Art = (string)((Json)images[0])["url"];
            }
        }

        var links=item.ContainsKey("external_urls")?item["external_urls"] as Json:null;
        if(links!=null&&links.ContainsKey("spotify"))Link=links["spotify"] as string;
        Position = Convert.ToDouble(d["progress_ms"]) / 1000;
        Duration = Convert.ToDouble(item["duration_ms"]) / 1000;
    }

    public async Task Command(string command, int value = 0)
    {
        Invalidate();
        string path = command == "volume" ? "volume?volume_percent=" + value : command == "seek" ? "seek?position_ms=" + value * 1000 : command;
        if(!string.IsNullOrEmpty(DeviceId))path+=(path.Contains("?")?"&":"?")+"device_id="+Uri.EscapeDataString(DeviceId);
        string target=DeviceId;
        try{
            await Client.Api("me/player/"+path,command=="next"||command=="previous"?"POST":"PUT");
        }catch(DeviceMissingException){
            if(target==DeviceId)Clear();
            throw;
        }
        if(target!=DeviceId)return;
        Invalidate();
        if (command == "pause" || command == "play")
            {Position=Position;Playing = command == "play";} if(command=="seek")Position=value;
    }
}
