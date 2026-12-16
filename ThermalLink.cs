using System.Diagnostics;
using System.IO.Pipes;
using System.Globalization;
using System.Text;

namespace QMonitor;

// The UI owns a same-user, read-only pipe. The helper never accepts commands.
internal sealed class ThermalLink : IDisposable
{
    record Reading(double Cpu, double Board, long At, string Report);
    volatile Reading? reading;
    readonly CancellationTokenSource stop = new();
    public bool Active { get; private set; }
    public string Status { get; private set; } = "未启用温度助手";
    public string Report => reading?.Report ?? Status;
    public static bool Installed => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "QMonitor","Sensors","QMonitor.Sensors.exe"));

    static void RequestReadings()
    {
        // No parameters cross the elevation boundary. Windows enforces the registered task ACL.
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true)!)!;
        service.Connect();
        dynamic task = service.GetFolder(@"\").GetTask("QMonitor Sensors");
        task.Run(null);
    }
    public (double,double) Read()
    {
        var r = reading;
        return r != null && Environment.TickCount64-r.At < 5500 ? (r.Cpu,r.Board) : (double.NaN,double.NaN);
    }

    public async Task Start()
    {
        if (Active) return;
        Active = true;
        Status = "温度助手连接中";
        string name = $"QMonitor-Sensors-{Process.GetCurrentProcess().SessionId}";
        try
        {
            using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(20000);
            var connection = pipe.WaitForConnectionAsync(timeout.Token);
            // A previous reader can still be finishing when the UI is restarted.
            for (int attempt=0;attempt<3 && !connection.IsCompleted;attempt++)
            {
                await Task.Run(RequestReadings,timeout.Token);
                await Task.WhenAny(connection,Task.Delay(2500,timeout.Token));
            }
            await connection;
            using var input = new StreamReader(pipe);
            while (await input.ReadLineAsync(stop.Token) is { } line)
            {
                var fields = line.Split('|');
                if (fields.Length!=3) continue;
                var current = new Reading(double.Parse(fields[0],CultureInfo.InvariantCulture), double.Parse(fields[1],CultureInfo.InvariantCulture), Environment.TickCount64,
                    Encoding.UTF8.GetString(Convert.FromBase64String(fields[2])));
                reading = current;
                Status = double.IsNaN(current.Cpu) || double.IsNaN(current.Board) ? "部分温度传感器不可用" : "温度助手已连接";
            }
            Status = "温度助手已断开";
        }
        catch (Exception e) { Status="温度助手未连接 · "+e.Message; }
        finally { Active=false; }
    }
    public void Dispose() => stop.Cancel();

}
