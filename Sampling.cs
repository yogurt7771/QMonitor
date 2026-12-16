using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace QMonitor;

internal enum Metric { Cpu, Gpu, Ram, Vram, Up, Down, Read, Write, CpuTemp, GpuTemp, BoardTemp }
internal sealed record Sample(DateTime Time, double[] Values, double RamGB, double VramGB)
{
    public double this[Metric m] => Values[(int)m];
}

internal sealed class Sampling : IDisposable
{
    const double GiB = 1073741824d;
    const double Missing = double.NaN;
    ulong idle, total;
    readonly Stopwatch elapsed = Stopwatch.StartNew();
    Dictionary<string,(long sent,long received)> network = [];
    readonly Disk disk = new();
    readonly Nvidia gpu = new();

    public Sample Read((double cpu, double board) temp)
    {
        var m = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
        bool ram = GlobalMemoryStatusEx(ref m) && m.Total > 0;
        var (up,down) = Traffic();
        var (read,write) = disk.Get();
        var (usage,used,capacity,heat) = gpu.Get();
        return new(DateTime.Now,
            [Cpu(), usage, ram ? 100d * (m.Total - m.Free) / m.Total : Missing, used,
             up, down, read, write, temp.cpu, heat, temp.board],
            ram ? m.Total/GiB : Missing, capacity);
    }

    double Cpu()
    {
        if (!GetSystemTimes(out var nowIdle, out var kernel, out var user)) return Missing;
        var now = kernel + user;
        var pct = total > 0 && now > total ? 100d * (1 - (nowIdle-idle)/(double)(now-total)) : Missing;
        total = now;
        idle = nowIdle;
        return Math.Clamp(pct,0,100);
    }

    (double,double) Traffic()
    {
        try
        {
            var current = new Dictionary<string,(long,long)>();
            double sent = 0, received = 0;
            bool valid = false;
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211) ||
                    adapter.Description.Contains("Virtual",StringComparison.OrdinalIgnoreCase)) continue;
                var stats = adapter.GetIPStatistics();
                current[adapter.Id] = (stats.BytesSent,stats.BytesReceived);
                if (network.TryGetValue(adapter.Id,out var old) &&
                    stats.BytesSent >= old.sent && stats.BytesReceived >= old.received)
                {
                    sent += stats.BytesSent - old.sent;
                    received += stats.BytesReceived - old.received;
                    valid = true;
                }
            }
            network = current;
            var seconds = elapsed.Elapsed.TotalSeconds;
            elapsed.Restart();
            if (valid && seconds > 0) return (sent/seconds, received/seconds);
        }
        catch(NetworkInformationException) { }
        return (Missing,Missing);
    }

    public void Dispose() { disk.Dispose(); gpu.Dispose(); }

    [StructLayout(LayoutKind.Sequential)]
    struct Memory { public uint Size,Load; public ulong Total,Free,Page,FreePage,Virtual,FreeVirtual,Extended; }
    [DllImport("kernel32")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Memory m);

    sealed class Disk : IDisposable
    {
        readonly nint query, reads, writes;
        public Disk()
        {
            if (PdhOpenQueryW(0,0,out query)!=0) return;
            PdhAddEnglishCounterW(query,@"\PhysicalDisk(_Total)\Disk Read Bytes/sec",0,out reads);
            PdhAddEnglishCounterW(query,@"\PhysicalDisk(_Total)\Disk Write Bytes/sec",0,out writes);
            PdhCollectQueryData(query);
        }
        public (double,double) Get() =>
            query!=0 && PdhCollectQueryData(query)==0 ? (Value(reads),Value(writes)) : (Missing,Missing);
        static double Value(nint counter) =>
            counter!=0 && PdhGetFormattedCounterValue(counter,0x200,0,out var value)==0 &&
            value.Status<=1 ? value.Number : Missing;
        public void Dispose() { if (query!=0) PdhCloseQuery(query); }
        [StructLayout(LayoutKind.Sequential)] struct Formatted { public uint Status; public double Number; }
        [DllImport("pdh")] static extern uint PdhOpenQueryW(nint src,nint user,out nint query);
        [DllImport("pdh",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint PdhAddEnglishCounterW(nint query,string path,nint user,out nint counter);
        [DllImport("pdh")] static extern uint PdhCollectQueryData(nint query);
        [DllImport("pdh")] static extern uint PdhGetFormattedCounterValue(nint ctr,uint format,nint type,out Formatted result);
        [DllImport("pdh")] static extern uint PdhCloseQuery(nint query);
    }

    sealed class Nvidia : IDisposable
    {
        bool ready;
        nint device;
        public Nvidia()
        {
            try
            {
                ready = nvmlInit_v2()==0;
                if (ready && nvmlDeviceGetHandleByIndex_v2(0,out device)!=0) device=0;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        }
        public (double,double,double,double) Get()
        {
            if (device==0) return (Missing,Missing,Missing,Missing);
            bool ok = nvmlDeviceGetMemoryInfo(device,out var m)==0 && m.Total>0;
            return (nvmlDeviceGetUtilizationRates(device,out var u)==0 ? u.Gpu : Missing,
                ok ? 100d*m.Used/m.Total : Missing, ok ? m.Total/GiB : Missing,
                nvmlDeviceGetTemperature(device,0,out var c)==0 ? c : Missing);
        }
        public void Dispose() { if(ready) nvmlShutdown(); }
        [StructLayout(LayoutKind.Sequential)] struct GpuMemory { public ulong Total,Free,Used; }
        [StructLayout(LayoutKind.Sequential)] struct Util { public uint Gpu,Mem; }
        [DllImport("nvml")] static extern int nvmlInit_v2();
        [DllImport("nvml")] static extern int nvmlShutdown();
        [DllImport("nvml")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out nint device);
        [DllImport("nvml")] static extern int nvmlDeviceGetUtilizationRates(nint device,out Util rates);
        [DllImport("nvml")] static extern int nvmlDeviceGetMemoryInfo(nint device,out GpuMemory memory);
        [DllImport("nvml")] static extern int nvmlDeviceGetTemperature(nint device,uint sensor,out uint temp);
    }
}
