using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace QMonitor;

// The UI owns an unpredictable, same-user, read-only pipe. The helper never accepts commands.
internal sealed class ThermalLink : IDisposable
{
    record Reading(double Cpu, double Board, long At, string Report);
    volatile Reading? reading;
    readonly CancellationTokenSource stop = new();
    public bool Active { get; private set; }
    public string Status { get; private set; } = "未启用温度助手";
    public string Report => reading?.Report ?? Status;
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
        string name = "QMonitor-" + Guid.NewGuid().ToString("N");
        try
        {
            using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--temperatures "+name)
                { UseShellExecute=true, Verb="runas", WorkingDirectory=AppContext.BaseDirectory });
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(25000);
            await pipe.WaitForConnectionAsync(timeout.Token);
            using var input = new StreamReader(pipe);
            while (await input.ReadLineAsync(stop.Token) is { } line)
            {
                var fields = line.Split('|');
                if (fields.Length!=3) continue;
                var current = new Reading(double.Parse(fields[0]), double.Parse(fields[1]), Environment.TickCount64,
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

    public static void Serve(string name)
    {
        if (!name.StartsWith("QMonitor-") || !Guid.TryParseExact(name[9..],"N",out _)) return;
        try
        {
            using var pipe = new NamedPipeClientStream(".",name,PipeDirection.Out,PipeOptions.None,TokenImpersonationLevel.Identification);
            pipe.Connect(8000);
            using var output = new StreamWriter(pipe) { AutoFlush=true };
            using var sensors = new Thermals();
            sensors.Open();
            while (pipe.IsConnected)
            {
                var (cpu,board) = sensors.Read();
                output.WriteLine($"{cpu}|{board}|{Convert.ToBase64String(Encoding.UTF8.GetBytes(sensors.Diagnostic))}");
                Thread.Sleep(1000);
            }
        }
        catch (Exception) { /* A closed pipe also signals UI shutdown. */ }
    }
}
