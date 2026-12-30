using System;
using System.IO;
using System.Runtime.InteropServices;

// Since 2.0.213 the game's assemblies need the mscorlib of the Mono that the game brings along, so a program that uses them runs only there.
internal static class GameRuntime
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetDirs(string libraries, string settings);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetPath(string libraries);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Init(string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Open(IntPtr domain, string program);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Exec(IntPtr domain, IntPtr assembly, int count, string[] arguments);

    private static int Main(string[] arguments)
    {
        string game = Path.GetFullPath(arguments[0]), program = Path.GetFullPath(arguments[1]);
        bool windows = OperatingSystem.IsWindows();
        string managed = Path.Combine(game, "CoQ_Data", "Managed"), mono = Path.Combine(game, windows ? "" : "CoQ_Data", "MonoBleedingEdge");
        var library = NativeLibrary.Load(windows ? Path.Combine(mono, "EmbedRuntime", "mono-2.0-bdwgc.dll") : Path.Combine(mono, "x86_64", "libmonobdwgc-2.0.so"));
        T Call<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
        Call<SetDirs>("mono_set_dirs")(managed, Path.Combine(mono, "etc"));
        Call<SetPath>("mono_set_assemblies_path")(managed);
        var domain = Call<Init>("mono_jit_init")("checks");
        return Call<Exec>("mono_jit_exec")(domain, Call<Open>("mono_domain_assembly_open")(domain, program), 1, new[] { program });
    }
}
