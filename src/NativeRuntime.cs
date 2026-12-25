using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace JellyStatus;

// The ZIP carries the complete non-core ELF dependency graph. Preloading by
// absolute path avoids changing the server's LD_LIBRARY_PATH or installing OS
// packages. Keep these handles alive as long as the process can call the SDK.
internal static class NativeRuntime
{
    static readonly object Gate=new();
    static nint sdk;
    static readonly Dictionary<string,string> entries=new();
    static readonly List<nint> retained=new();
    internal static Dictionary<string,string> Report {get{lock(Gate)return new(entries);}}
    const int RTLD_NOW=2, RTLD_NOLOAD=4;
    [DllImport("libdl.so.2",EntryPoint="dlopen",CallingConvention=CallingConvention.Cdecl)]
    static extern nint AlreadyLoaded([MarshalAs(UnmanagedType.LPUTF8Str)]string name,int flags);
    internal static nint Load(string path)
    {
        lock(Gate){
            if(sdk!=0)return sdk;
            var handles=new List<nint>();
            var report=new Dictionary<string,string>();
            try {
                if(OperatingSystem.IsLinux()){
                    if(RuntimeInformation.ProcessArchitecture!=Architecture.X64)
                        throw new PlatformNotSupportedException("This Linux release supports x64 glibc only.");
                    var root=Path.Combine(Path.GetDirectoryName(typeof(Sdk).Assembly.Location)!,"dependencies","other_dependencies","linux-x64");
                    var order=Path.Combine(root,"load-order.txt");
                    if(!File.Exists(order))throw new DllNotFoundException("Bundled runtime is incomplete. Extract the entire release ZIP.");
                    var names=File.ReadAllLines(order);
                    var mandatory=new[]{"libatomic.so.1","libasound.so.2","libpulse.so.0","libX11.so.6"};
                    if(names.Length==0||names.Length>128||names.Distinct(StringComparer.Ordinal).Count()!=names.Length||
                       mandatory.Any(n=>!names.Contains(n)))throw new InvalidDataException("Invalid bundled runtime index.");
                    foreach(var name in names){
                        if(!Regex.IsMatch(name,@"\A[A-Za-z0-9_+.-]+\.so(?:\.[A-Za-z0-9_.-]+)?\z")||
                           name.Contains("..")||name.StartsWith("ld-linux")||
                           new[]{"libc.so.6","libm.so.6","libpthread.so.0","libdl.so.2","librt.so.1","libgcc_s.so.1","libstdc++.so.6","libresolv.so.2","libutil.so.1","libanl.so.1"}.Contains(name))
                            throw new InvalidDataException("Unexpected bundled library name.");
                        var absolute=Path.Combine(root,name);
                        if(!File.Exists(absolute))throw new DllNotFoundException("Missing bundled file: "+name+". Extract the entire ZIP.");
                        // Reuse a SONAME already mapped by the host instead of
                        // introducing a second copy of that library.
                        var handle=AlreadyLoaded(name,RTLD_NOW|RTLD_NOLOAD);
                        var reused=handle!=0;
                        if(!reused){
                            try{handle=NativeLibrary.Load(absolute);}
                            catch(Exception e){throw new DllNotFoundException("Bundled "+name+": "+e.Message,e);}
                        }
                        handles.Add(handle);
                        report[name]=reused?"Already loaded by host":"Available · bundled";
                    }
                }
                var loaded=NativeLibrary.Load(path);
                retained.AddRange(handles);
                foreach(var pair in report)entries[pair.Key]=pair.Value;
                return sdk=loaded;
            }catch{
                for(int i=handles.Count-1;i>=0;i--)NativeLibrary.Free(handles[i]);
                throw;
            }
        }
    }
}
