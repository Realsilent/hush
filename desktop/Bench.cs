using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;

partial class App
{
    async Task Sample(string name)
    {
        using (var p = Process.GetCurrentProcess())
        {
            int layoutPasses=0;
            EventHandler count=delegate{layoutPasses++;};
            w.LayoutUpdated+=count;
            var cpu = p.TotalProcessorTime;
            var timer = Stopwatch.StartNew();
            await Task.Delay(10000);
            w.LayoutUpdated-=count;
            p.Refresh();
            Console.WriteLine("{0} layout passes={1}",name,layoutPasses);
            Console.WriteLine("{0} WorkingSetMiB={1:F2} PrivateMiB={2:F2} CPU_one_core={3:F3}%", name, p.WorkingSet64 / 1048576d, p.PrivateMemorySize64 / 1048576d, (p.TotalProcessorTime - cpu).TotalSeconds * 100 / timer.Elapsed.TotalSeconds);
        }
    }

    async void Benchmark(object sender, EventArgs args)
    {
        w.ContentRendered -= Benchmark;
        string tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try
        {
            Console.WriteLine("First render from process start {0:F0} ms", (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds);
            await Sample("Idle");
            using (var b = new BinaryWriter(File.Create(tmp)))
            {
                int len = 44100 * 2 * 30;
                b.Write("RIFF".ToCharArray());
                b.Write(len + 36);
                b.Write("WAVEfmt ".ToCharArray());
                b.Write(16);
                b.Write((short)1);
                b.Write((short)1);
                b.Write(44100);
                b.Write(88200);
                b.Write((short)2);
                b.Write((short)16);
                b.Write("data".ToCharArray());
                b.Write(len);
                b.Write(new byte[len]);
            }

            var song=new Row{File=tmp};await Metadata.Load(song,()=>true);Console.WriteLine("Duration property "+(song.Length??"unavailable"));local.Start(tmp);
            await Task.Delay(1200);
            if (!local.Playing || local.Position <= 0 || local.Duration < 29)
                throw new Exception("Audio did not advance.");
            await local.Command("pause");
            if (local.Playing)
                throw new Exception("Pause failed");
            await local.Command("seek", 3);
            await local.Command("play");
            await Sample("WAV");
            Console.WriteLine("End position {0:F2} s", local.Position);
            if (local.Position < 12)
                throw new Exception("Seek or playback failed");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            Environment.ExitCode = 1;
        }

        {
            if(local.Audio!=null)local.Audio.Close();
            await Task.Delay(250);
            File.Delete(tmp);
            w.Close();
        }
    }
}


