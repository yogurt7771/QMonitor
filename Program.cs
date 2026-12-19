using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace QMonitor;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var singleton=new Mutex(true,@"Local\QMonitor.1",out var acquired);
        // After an update the previous instance is still exiting.
        if(!acquired && args.Contains("--restart"))
            try { acquired=singleton.WaitOne(TimeSpan.FromSeconds(15)); }
            catch(AbandonedMutexException) { acquired=true; }
        if(!acquired) return;
        Updater.Cleanup();
        Settings.Current=Settings.Load();
        ApplicationConfiguration.Initialize();
        using var monitor=new MonitorContext(args.Contains("--sensors") || ThermalLink.Installed,args.Contains("--diagnose"));
        Application.Run(monitor);
    }
}

internal sealed class MonitorContext : ApplicationContext
{
    readonly Surface panel=new(), popup=new(true);
    Surface? docked;
    readonly ThermalLink link=new();
    readonly Queue<Sample> history=new();
    readonly CancellationTokenSource stop=new();
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu=new();
    readonly System.Windows.Forms.Timer timer=new(){ Interval=80 };
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly bool diagnose;
    Taskbar? taskbar;
    Charts? charts;
    int hot=-1;
    bool paused;
    long located;
    string? error;
    long lastReport;
    Release? release;
    Version? announced;
    bool installing;
    readonly ToolStripMenuItem update=new("检查更新");
    PeriodicTimer? sampler;
    SettingsForm? settingsForm;
    readonly Icon icon;
    [DllImport("user32")] static extern bool DestroyIcon(nint icon);
    static Icon CreateIcon()
    {
        using var image=new Bitmap(64,64);
        using var g=Graphics.FromImage(image);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.FillEllipse(Brushes.RoyalBlue,1,1,61,61);
        using var p=new Pen(Color.White,5){LineJoin=System.Drawing.Drawing2D.LineJoin.Round};
        g.DrawLines(p,new Point[]{new(8,34),new(20,34),new(27,18),new(36,46),new(43,29),new(55,29)});
        var h=image.GetHicon();
        using var borrowed=Icon.FromHandle(h);
        var copy=(Icon)borrowed.Clone();
        DestroyIcon(h);
        return copy;
    }

    public MonitorContext(bool enableSensors,bool diagnose)
    {
        this.diagnose=diagnose;
        panel.Text="QMonitor";
        popup.Text="QMonitor details";
        _=panel.Handle;
        icon=CreateIcon();
        var toggle=new ToolStripMenuItem("显示监控面板") {Checked=true,CheckOnClick=true};
        toggle.CheckedChanged+=(_,_)=> {paused=!toggle.Checked; RefreshPanel();};
        menu.Items.Add(toggle);
        var heat=new ToolStripMenuItem("连接温度助手");
        heat.Click+=async (_,_)=>await link.Start();
        menu.Items.Add(heat);
        menu.Items.Add("传感器状态",null,(_,_)=>MessageBox.Show(
            link.Status+Environment.NewLine+link.Report+Environment.NewLine+error,"QMonitor"));
        menu.Opening+=(_,_)=> {heat.Enabled=!link.Active; heat.Text=link.Active?link.Status:"连接温度助手";};
        menu.Items.Add("设置…",null,(_,_)=>OpenSettings());
        update.Click+=async (_,_)=>await UpdateClicked();
        menu.Items.Add(update);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出 QMonitor",null,(_,_)=>ExitThread());
        tray=new NotifyIcon {Icon=icon,Text="QMonitor",ContextMenuStrip=menu,Visible=true};
        tray.BalloonTipClicked+=async (_,_)=>await UpdateClicked();
        tray.MouseClick+=(_,e)=> {if(e.Button==MouseButtons.Left)toggle.Checked=!toggle.Checked;};
        panel.MouseUp+=OpenPanelMenu;
        timer.Tick+=(_,_)=>TrackHover();
        timer.Start();
        _=Task.Run(SampleLoop);
        _=Task.Run(PositionLoop);
        _=Task.Run(UpdateLoop);
        if(enableSensors)
            panel.BeginInvoke(async ()=>await link.Start());
    }

    async Task UpdateLoop()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30),stop.Token);
            // The previous instance may still have held its image when startup cleanup ran.
            Updater.Cleanup();
            do
            {
                if(Settings.Current.CheckUpdates) try
                {
                    var found=await Updater.Check(stop.Token);
                    if(found!=null) Post(()=>Offer(found));
                }
                catch(Exception e) when(e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { }
                await Task.Delay(TimeSpan.FromHours(24),stop.Token);
            } while(true);
        }
        catch(OperationCanceledException) { }
    }

    void Offer(Release found)
    {
        release=found;
        update.Text=$"更新到 v{found.Version}…";
        if(announced==found.Version) return;
        announced=found.Version;
        tray.ShowBalloonTip(8000,"QMonitor 有新版本",$"v{found.Version} 已发布。点这里或右击托盘图标更新。",ToolTipIcon.Info);
    }

    async Task UpdateClicked()
    {
        if(installing) return;
        installing=true;
        update.Enabled=false;
        try
        {
            if(release==null)
            {
                var found=await Updater.Check();
                if(found==null)
                {
                    MessageBox.Show($"当前版本 v{Updater.Current} 已是最新。","QMonitor");
                    return;
                }
                Offer(found);
            }
            var r=release!;
            if(MessageBox.Show($"下载并安装 QMonitor v{r.Version}？\n\n当前版本 v{Updater.Current}。安装后 QMonitor 会自动重启，温度读取器保持不变。",
                "QMonitor 更新",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK) return;
            await Updater.Install(r);
            Updater.Restart();
            ExitThread();
        }
        catch(Exception e)
        {
            var page=release?.Page;
            if(MessageBox.Show($"更新失败：{e.Message}"+(page!=null?"\n\n要打开发布页手动下载吗？":""),"QMonitor 更新",
                page!=null?MessageBoxButtons.YesNo:MessageBoxButtons.OK,MessageBoxIcon.Warning)==DialogResult.Yes)
                Process.Start(new ProcessStartInfo(page!){UseShellExecute=true});
        }
        finally
        {
            installing=false;
            update.Enabled=true;
        }
    }

    void OpenSettings()
    {
        if(settingsForm is { IsDisposed:false }) { settingsForm.Activate(); return; }
        settingsForm=new SettingsForm(ApplySettings);
        settingsForm.Show();
    }

    // Live preview: the settings window calls this on every change and again on cancel.
    void ApplySettings()
    {
        var s=Settings.Current;
        try { if(sampler!=null) sampler.Period=TimeSpan.FromSeconds(s.IntervalSeconds); } catch(ObjectDisposedException) { }
        while(history.Count>0 && (history.Last().Time-history.Peek().Time).TotalSeconds>s.HistorySeconds+s.IntervalSeconds/2)
            history.Dequeue();
        if(history.Count>0) charts=new Charts(history.ToArray());
        hot=-1;
        RefreshPanel();
    }

    void Post(Action action)
    {
        if(stop.IsCancellationRequested) return;
        try { panel.BeginInvoke(action); } catch(InvalidOperationException) { }
    }

    async Task PositionLoop()
    {
        using var tick=new PeriodicTimer(TimeSpan.FromMilliseconds(550));
        Taskbar? previous=null;
        do
        {
            Taskbar? layout=null;
            try { layout=Taskbar.Detect(previous); }
            catch(Exception e) { error=e.Message; }
            previous=layout;
            Post(()=>
            {
                located=clock.ElapsedMilliseconds;
                if(layout==taskbar) return;
                taskbar=layout;
                hot=-1;
                RefreshPanel();
            });
        } while(await tick.WaitForNextTickAsync(stop.Token));
    }

    async Task SampleLoop()
    {
        using var metrics=new Sampling();
        using var tick=sampler=new PeriodicTimer(TimeSpan.FromSeconds(Settings.Current.IntervalSeconds));
        do
        {
            try
            {
                var sample=metrics.Read(link.Read());
                Post(()=>Receive(sample));
            }
            catch(Exception e){error=e.Message;}
        } while(await tick.WaitForNextTickAsync(stop.Token));
    }

    void Receive(Sample value)
    {
        var s=Settings.Current;
        int capacity=(int)Math.Ceiling(s.HistorySeconds/s.IntervalSeconds)+1;
        while(history.Count>=capacity || (history.Count>0 && (value.Time-history.Peek().Time).TotalSeconds>s.HistorySeconds+s.IntervalSeconds/2))
            history.Dequeue();
        history.Enqueue(value);
        charts=new Charts(history.ToArray());
        string P(Metric m)=>double.IsFinite(value[m])?$"{value[m]:0}%":"—";
        tray.Text=$"QMonitor · CPU {P(Metric.Cpu)} · 内存 {P(Metric.Ram)} · GPU {P(Metric.Gpu)} · 显存 {P(Metric.Vram)}";
        RefreshPanel();
        if(diagnose && taskbar!=null && clock.ElapsedMilliseconds-lastReport>=5000 && clock.ElapsedMilliseconds<90000)
        {
            lastReport=clock.ElapsedMilliseconds;
            try
            {
                string output=Path.Combine(Environment.CurrentDirectory,"local","diagnostics");
                Directory.CreateDirectory(output);
                string summary=string.Join(Environment.NewLine,Enum.GetValues<Metric>().Select(m=>$"{m}: {value[m]}"));
                File.WriteAllText(Path.Combine(output,"report.txt"),
                    $"{value.Time:O} samples={history.Count}\r\n{taskbar}\r\n{summary}\r\n{link.Report}\r\n{error}");
                using var panelImage=charts.Panel(taskbar,-1);
                panelImage.Save(Path.Combine(output,"panel.png"),System.Drawing.Imaging.ImageFormat.Png);
                for(int i=0;i<Settings.Current.Columns.Count;i++)
                {
                    using var detail=charts.Popup(i,taskbar.Dpi);
                    detail.Save(Path.Combine(output,$"detail-{i}.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch(Exception e){error=e.Message;}
        }
    }
    void TrackHover()
    {
        if(taskbar==null || paused) return;
        if(clock.ElapsedMilliseconds-located>2200)
        {
            taskbar=null;
            RefreshPanel();
            return;
        }
        var p=Cursor.Position;
        var r=taskbar.Panel;
        int next=r.Contains(p) && !menu.Visible?Charts.GroupAt((p.X-r.Left)*(float)Charts.DesignWidth/r.Width):-1;
        if(hot!=next) {hot=next;RefreshPanel();}
    }

    void OpenPanelMenu(object? sender,MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Right) menu.Show(Cursor.Position);
    }

    void RefreshPanel()
    {
        if(taskbar==null || charts==null || paused)
        {
            panel.Clear();
            docked?.Clear();
            popup.Clear();
            return;
        }
        var r=taskbar.Panel;
        using var main=charts.Panel(taskbar,hot);
        if(taskbar.Floating)
        {
            docked?.Clear();
            panel.Present(main,r.Location);
        }
        else
        {
            panel.Clear();
            try
            {
                if(docked==null || docked.Host!=taskbar.Handle || !docked.IsHandleCreated)
                {
                    docked?.Dispose();
                    docked=new Surface(host:taskbar.Handle) { Text="QMonitor" };
                    docked.MouseUp+=OpenPanelMenu;
                }
                docked.Present(main,new(r.Left-taskbar.Bounds.Left,r.Top-taskbar.Bounds.Top));
            }
            catch(Exception e) when(e is System.ComponentModel.Win32Exception or ObjectDisposedException)
            {
                // Explorer can replace the parent between measurement and painting.
                error=e.Message;
                docked?.Dispose();
                docked=null;
                popup.Clear();
                return;
            }
        }
        if(hot<0){popup.Clear();return;}
        using var detail=charts.Popup(hot,taskbar.Dpi);
        int gap=taskbar.Dpi/12;
        int x=(int)(r.Left+Charts.Center(hot)*r.Width/Charts.DesignWidth-detail.Width/2);
        x=Math.Clamp(x,taskbar.Bounds.Left+gap,taskbar.Bounds.Right-gap-detail.Width);
        popup.Present(detail,new(x,r.Top-detail.Height-gap));
    }

    protected override void ExitThreadCore()
    {
        timer.Stop();
        stop.Cancel();
        link.Dispose();
        tray.Visible=false;
        tray.Dispose();
        icon.Dispose();
        panel.Dispose();
        docked?.Dispose();
        popup.Dispose();
        menu.Dispose();
        timer.Dispose();
        settingsForm?.Dispose();
        base.ExitThreadCore();
    }
}
