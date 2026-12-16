using LibreHardwareMonitor.Hardware;

namespace QMonitor;

internal sealed class Thermals : IDisposable
{
    readonly Computer computer = new() { IsCpuEnabled = true, IsMotherboardEnabled = true };
    readonly List<IHardware> devices = [];
    public string Diagnostic { get; private set; } = "Starting";

    public void Open()
    {
        computer.Open();
        foreach (var h in computer.Hardware) Add(h);
    }
    void Add(IHardware h)
    {
        devices.Add(h);
        foreach (var sub in h.SubHardware) Add(sub);
    }

    public (double cpu, double board) Read()
    {
        var result = new List<string>();
        var cpu = double.NaN;
        var mb = double.NaN;
        int cpuRank = 100;
        foreach (var h in devices)
        {
            try { h.Update(); }
            catch(Exception ex) { result.Add(ex.Message); continue; }
            result.Add($"{h.HardwareType} {h.Name}");
            foreach (var s in h.Sensors.Where(s => s.SensorType == SensorType.Temperature))
            {
                result.Add($"  {s.Name}: {s.Value}");
                if (s.Value is not float v || v is <= 0 or > 130) continue;
                string name = s.Name.Trim().ToLowerInvariant();
                if (h.HardwareType == HardwareType.Cpu)
                {
                    int rank = name switch
                    {
                        "core (tctl/tdie)" or "cpu package" or "cpu (tctl/tdie)" => 0,
                        "core (tdie)" or "core (tctl)" => 1,
                        "core average" => 2,
                        _ => 100
                    };
                    if(rank < cpuRank) { cpuRank = rank; cpu = v; }
                }
                else if (name is "motherboard" or "system" or "mainboard" or "motherboard temperature" or "mb")
                    mb = v;
            }
        }
        Diagnostic = string.Join(Environment.NewLine, result);
        return (cpu, mb);
    }
    public void Dispose() => computer.Close();
}
