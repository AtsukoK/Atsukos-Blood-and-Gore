using System;
using System.IO;
using System.Linq;
using Mono.Cecil;

static class Program
{
    static int Main(string[] a)
    {
        if (a.Length < 1 || !File.Exists(a[0])) { Console.Error.WriteLine("AggrOpt: no such DLL"); return 1; }
        string dll = Path.GetFullPath(a[0]), pdb = Path.ChangeExtension(dll, ".pdb");
        bool hasPdb = File.Exists(pdb);
        byte[] bytes = File.ReadAllBytes(dll);
        var resolver = new DefaultAssemblyResolver(); resolver.AddSearchDirectory(Path.GetDirectoryName(dll));
        foreach (var d in new[] { "G:/Games/SPT-5 Client/BepInEx/interop", "G:/Games/SPT-5 Client/BepInEx/core", "G:/Games/SPT-5 Client/BepInEx/plugins", "G:/Games/SPT-5 Client/dotnet" })
            if (Directory.Exists(d)) foreach (var sub in Directory.GetDirectories(d, "*", SearchOption.AllDirectories).Prepend(d)) resolver.AddSearchDirectory(sub);
        for (int i = 1; i < a.Length; i++) if (Directory.Exists(a[i])) resolver.AddSearchDirectory(a[i]);
        int marked = 0, skipped = 0;
        try {
        using (var ms = new MemoryStream(bytes))
        using (var pdbStream = hasPdb ? new MemoryStream(File.ReadAllBytes(pdb)) : null)
        {
            var rp = new ReaderParameters { AssemblyResolver = resolver, ReadSymbols = hasPdb, SymbolStream = pdbStream };
            using var asm = AssemblyDefinition.ReadAssembly(ms, rp);
            foreach (var t in asm.MainModule.GetTypes())
                foreach (var m in t.Methods)
                {
                    if (!m.HasBody || m.IsAbstract || m.IsPInvokeImpl || m.IsInternalCall || m.IsRuntime) { skipped++; continue; }
                    if (m.IsConstructor && m.IsStatic) { skipped++; continue; }
                    if (m.AggressiveOptimization) continue;
                    m.AggressiveOptimization = true; marked++;
                }
            string tmp = dll + ".aggropt.tmp";
            try { asm.Write(tmp, new WriterParameters { WriteSymbols = hasPdb }); }
            catch (Exception e) { Console.Error.WriteLine("AggrOpt: write failed: " + e); try { File.Delete(tmp); } catch { } return 2; }
        }
        File.Copy(dll + ".aggropt.tmp", dll, true); File.Delete(dll + ".aggropt.tmp");
        string tpdb = dll + ".aggropt.pdb"; if (File.Exists(Path.ChangeExtension(dll + ".aggropt.tmp", ".pdb"))) { File.Copy(Path.ChangeExtension(dll + ".aggropt.tmp", ".pdb"), pdb, true); File.Delete(Path.ChangeExtension(dll + ".aggropt.tmp", ".pdb")); }
        } catch (Exception e) { Console.Error.WriteLine("AggrOpt: failed: " + e); return 3; }
        Console.WriteLine($"AggrOpt: {marked} methods marked AggressiveOptimization in {Path.GetFileName(dll)} ({skipped} skipped)");
        return 0;
    }
}
