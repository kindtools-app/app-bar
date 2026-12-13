using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace AppBar.App.Diagnostics;

/// <summary>Rozbicie pamięci procesu do logu (<c>--memory-report</c>): sterta .NET, zestaw roboczy, moduły.</summary>
internal static class MemoryReport
{
    public static string Build()
    {
        var gc = GC.GetGCMemoryInfo();
        using var p = Process.GetCurrentProcess();
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        sb.Append(ci, $"pamięć: zestaw roboczy {Mb(p.WorkingSet64)}, prywatne zatwierdzone {Mb(p.PrivateMemorySize64)}, ");
        // GetGCMemoryInfo opisuje ostatnie sprzątanie – bez żadnego zwraca zera, więc też bieżący stan sterty
        sb.Append(ci, $"sterta .NET {Mb(GC.GetTotalMemory(false))} (przydzielono łącznie {Mb(GC.GetTotalAllocatedBytes())}, po ostatnim GC {Mb(gc.HeapSizeBytes)}), ");
        sb.Append(ci, $"GC gen0/1/2 {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}");

        var modules = p.Modules.Cast<ProcessModule>().ToList();
        sb.Append(ci, $"; moduły {modules.Count}, obrazy razem {Mb(modules.Sum(m => (long)m.ModuleMemorySize))}; największe:");
        foreach (var m in modules.OrderByDescending(m => m.ModuleMemorySize).Take(10))
            sb.Append(ci, $" {m.ModuleName} {Mb(m.ModuleMemorySize)},");
        foreach (var m in modules) m.Dispose();
        return sb.ToString().TrimEnd(',');
    }

    private static string Mb(long bytes) => (bytes / 1048576.0).ToString("F1", CultureInfo.InvariantCulture) + " MB";
}
