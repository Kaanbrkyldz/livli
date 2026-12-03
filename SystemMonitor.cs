using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace Livli;

// Whole-system load (for Lively's livelySystemInformation wallpapers) and Livli's own load (for the window's meter).
// Sampled once per second, and only while someone needs it: a visible system-info wallpaper or the open window.
sealed class SystemMonitor
{
    public record Stats(string SystemJson, double LivliCpu, double LivliGpu, double LivliRamMb);

    static readonly string CpuName = ReadCpuName(), GpuName = ReadGpuName();
    long idle0, kernel0, user0;
    long netDown0, netUp0, netTime0;
    readonly Dictionary<int, TimeSpan> cpu0 = [];
    long cpuTime0;
    readonly GpuSampler gpu = new();

    public Stats Sample(IReadOnlyCollection<int> livliPids)
    {
        // System CPU from idle/kernel/user time deltas (kernel time includes idle).
        Native.GetSystemTimes(out var idle, out var kernel, out var user);
        long dIdle = idle - idle0, dTotal = kernel - kernel0 + user - user0;
        double cpu = dTotal > 0 && idle0 != 0 ? Math.Clamp(100.0 * (1 - (double)dIdle / dTotal), 0, 100) : 0;
        (idle0, kernel0, user0) = (idle, kernel, user);

        var mem = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        Native.GlobalMemoryStatusEx(ref mem);

        // Network: the busiest real interface.
        long down = 0, up = 0;
        string netName = "";
        long best = -1;
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var s = n.GetIPStatistics();
            down += s.BytesReceived;
            up += s.BytesSent;
            if (s.BytesReceived > best) (best, netName) = (s.BytesReceived, n.Description);
        }
        long now = Stopwatch.GetTimestamp();
        double secs = netTime0 == 0 ? 0 : (now - netTime0) / (double)Stopwatch.Frequency;
        double netDown = secs > 0 ? Math.Max(0, (down - netDown0) / secs) : 0, netUp = secs > 0 ? Math.Max(0, (up - netUp0) / secs) : 0;
        (netDown0, netUp0, netTime0) = (down, up, now);

        var gpuByInstance = gpu.Sample();
        double gpuTotal = Math.Min(100, gpuByInstance.Values.Sum());
        double livliGpu = Math.Min(100, gpuByInstance.Where(kv => livliPids.Contains(GpuSampler.Pid(kv.Key))).Sum(kv => kv.Value));

        // Livli's own CPU and memory (this app + its WebView2 processes).
        double livliCpu = 0, ram = 0;
        long cpuTime = Stopwatch.GetTimestamp();
        double wall = cpuTime0 == 0 ? 0 : (cpuTime - cpuTime0) / (double)Stopwatch.Frequency;
        foreach (var pid in livliPids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                ram += p.WorkingSet64;
                var t = p.TotalProcessorTime;
                if (wall > 0 && cpu0.TryGetValue(pid, out var t0)) livliCpu += (t - t0).TotalSeconds / wall / Environment.ProcessorCount * 100;
                cpu0[pid] = t;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // process just exited
        }
        foreach (var gone in cpu0.Keys.Except(livliPids).ToList()) cpu0.Remove(gone);
        cpuTime0 = cpuTime;

        var json = JsonSerializer.Serialize(new
        {
            NameCpu = CpuName, NameGpu = GpuName, NameNetCard = netName,
            CurrentCpu = Math.Round(cpu, 1), CurrentGpu3D = Math.Round(gpuTotal, 1),
            CurrentRamAvail = (long)(mem.ullAvailPhys / (1024 * 1024)), TotalRam = (long)(mem.ullTotalPhys / (1024 * 1024)),
            CurrentNetDown = Math.Round(netDown), CurrentNetUp = Math.Round(netUp),
        });
        return new Stats(json, Math.Max(0, livliCpu), livliGpu, ram / (1024 * 1024));
    }

    static string ReadCpuName() =>
        Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")?.GetValue("ProcessorNameString") is string s ? s.Trim() : "CPU";

    // The display adapter with the most dedicated memory (skips integrated/basic adapters on multi-GPU PCs).
    static string ReadGpuName()
    {
        using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        string name = "GPU";
        long bestMem = -1;
        foreach (var sub in cls?.GetSubKeyNames() ?? [])
        {
            if (!int.TryParse(sub, out _)) continue;
            try
            {
                using var k = cls!.OpenSubKey(sub);
                if (k?.GetValue("DriverDesc") is not string desc) continue;
                long memSize = k.GetValue("HardwareInformation.qwMemorySize") switch { long l => l, byte[] b when b.Length >= 8 => BitConverter.ToInt64(b), _ => 0 };
                if (memSize > bestMem) (bestMem, name) = (memSize, desc);
            }
            catch (System.Security.SecurityException) { } // some adapter keys are locked
        }
        return name;
    }
}

// Per-process GPU 3D utilization from the "GPU Engine" performance counters (what Task Manager shows).
sealed class GpuSampler
{
    PerformanceCounterCategory? category = TryCategory();
    Dictionary<string, CounterSample> previous = [];

    static PerformanceCounterCategory? TryCategory()
    {
        try { return PerformanceCounterCategory.Exists("GPU Engine") ? new PerformanceCounterCategory("GPU Engine") : null; }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return null; }
    }

    // Instance name -> utilization % since the previous call (3D engines only).
    public Dictionary<string, double> Sample()
    {
        var result = new Dictionary<string, double>();
        if (category == null) return result;
        var current = new Dictionary<string, CounterSample>();
        try
        {
            var data = category.ReadCategory()["Utilization Percentage"];
            if (data == null) return result;
            foreach (InstanceData d in data.Values)
            {
                if (!d.InstanceName.EndsWith("engtype_3D", StringComparison.Ordinal)) continue;
                current[d.InstanceName] = d.Sample;
                if (previous.TryGetValue(d.InstanceName, out var p)) result[d.InstanceName] = CounterSample.Calculate(p, d.Sample);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            category = null; // counters unavailable on this PC: stop trying
        }
        previous = current;
        return result;
    }

    // "pid_1234_luid_0x..._engtype_3D" -> 1234
    public static int Pid(string instance)
    {
        var parts = instance.Split('_');
        return parts.Length > 1 && parts[0] == "pid" && int.TryParse(parts[1], out var pid) ? pid : -1;
    }
}
