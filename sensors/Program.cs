using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using QMonitor;

// Fixed-purpose reader: no command line, configuration, plugins or data from clients.
if (args.Length != 0) return 1;
var name = $"QMonitor-Sensors-{Process.GetCurrentProcess().SessionId}";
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
        var report=Convert.ToBase64String(Encoding.UTF8.GetBytes(sensors.Diagnostic));
        output.WriteLine(FormattableString.Invariant($"{cpu}|{board}|{report}"));
        Thread.Sleep(1000);
    }
}
catch (IOException) { /* Pipe closes on UI exit. */ }
catch (Exception) { return 2; }
return 0;
