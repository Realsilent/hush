using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// Windows property handlers read tags without opening a playback device.
// Only visible, local files enter this queue.
static class Metadata {
 [StructLayout(LayoutKind.Sequential)] struct Key {
    public Guid Format;public uint Id;
    public Key(string format,uint id){Format=new Guid(format);Id=id;}
 }
 [StructLayout(LayoutKind.Explicit, Size=24)] struct Value {
    [FieldOffset(0)]public ushort Type;
    [FieldOffset(8)]public long Number;
    [FieldOffset(8)]public IntPtr String;
 }
 [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Store {
    void Count(out uint count);
    void At(uint index,out Key key);
    void Read(ref Key key,out Value value);
 }
 [DllImport("shell32",CharSet=CharSet.Unicode,PreserveSig=false)]
 static extern void SHGetPropertyStoreFromParsingName(string name,IntPtr bind,uint flags,ref Guid iid,out Store store);
 [DllImport("ole32")]static extern int PropVariantClear(ref Value value);
 static string Read(Store store,Key key){
    Value v;store.Read(ref key,out v);
    try{
        if(v.Type==31)return Marshal.PtrToStringUni(v.String);
        if(v.Type==21 && v.Number>0){
            long seconds=v.Number/10000000;
            return seconds/60+":"+(seconds%60).ToString("00");
        }
        return null;
    }finally{PropVariantClear(ref v);}
 }
 static string[] Tags(string file){
    if(!File.Exists(file)||file.StartsWith(@"\\",StringComparison.Ordinal))return null;
    var iid=typeof(Store).GUID;Store store=null;
    try{
        SHGetPropertyStoreFromParsingName(file,IntPtr.Zero,0,ref iid,out store);
        return new[]{
            Read(store,new Key("64440490-4C8B-11D1-8B70-080036B11A03",3)),
            Read(store,new Key("56A3372E-CE9C-11D2-9F0E-006097C686F6",4)),
            Read(store,new Key("F29F85E0-4FF9-1068-AB91-08002B27B3D9",2)),
            Read(store,new Key("56A3372E-CE9C-11D2-9F0E-006097C686F6",13))
        };
    }catch(COMException){return null;}catch(UnauthorizedAccessException){return null;}catch(IOException){return null;}catch(ArgumentException){return null;}
    finally{if(store!=null)Marshal.ReleaseComObject(store);}
 }
 static readonly System.Threading.SemaphoreSlim gate=new System.Threading.SemaphoreSlim(2);
 internal static async Task Load(Row row,Func<bool> needed){
    if(row==null||row.File==null||row.Inspected)return;
    row.Inspected=true;
    await gate.WaitAsync();
    try{
        if(!needed()){row.Inspected=false;return;}
        var tags=await Task.Run(()=>Tags(row.File));if(tags==null)return;
        row.Length=tags[0];row.Album=tags[1]??row.Album;row.Song=tags[2]??row.Song;row.Performer=tags[3]??row.Performer;
    }finally{gate.Release();}
 }
}
