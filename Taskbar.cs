using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace QMonitor;

internal sealed record Taskbar(Rectangle Bounds, Rectangle Panel, int Dpi, int? StartX, bool Floating)
{
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int L,T,R,B; public Rectangle Value => Rectangle.FromLTRB(L,T,R,B); }
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern nint FindWindow(string cls, string? title);
    [DllImport("user32")] static extern bool GetWindowRect(nint handle, out Rect rect);
    [DllImport("user32")] static extern uint GetDpiForWindow(nint handle);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool IsWindowVisible(nint handle);

    public static Taskbar? Detect()
    {
        var h = FindWindow("Shell_TrayWnd",null);
        if(h==0 || !IsWindowVisible(h) || !GetWindowRect(h,out var rect)) return null;
        var bar=rect.Value;
        int dpi=(int)GetDpiForWindow(h);
        double s=dpi/96d;
        var screen = Screen.FromHandle(h).Bounds;
        if(dpi<=0 || Rectangle.Intersect(screen,bar).Height < bar.Height*.8 || bar.Width<bar.Height) return null;
        var fg = GetForegroundWindow();
        if(fg!=h && GetWindowRect(fg,out var active) && active.Value.Contains(screen)) return null;

        int? start=null;
        List<SpanX> occupied=[];
        var root=AutomationElement.FromHandle(h);
        var condition = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Pane));
        var cache = new CacheRequest { AutomationElementMode=AutomationElementMode.None };
        cache.Add(AutomationElement.BoundingRectangleProperty);
        cache.Add(AutomationElement.ClassNameProperty);
        cache.Add(AutomationElement.AutomationIdProperty);
        cache.Add(AutomationElement.ControlTypeProperty);
        bool hasTray=false,hasApps=false;
        using (cache.Activate())
        {
            foreach (AutomationElement item in root.FindAll(TreeScope.Descendants,condition))
            {
                var a=item.Cached;
                var r=a.BoundingRectangle;
                if (r.IsEmpty || r.Height<=0 || r.Width<=0 || r.Bottom<=bar.Top || r.Top>=bar.Bottom) continue;
                var cls=a.ClassName ?? "";
                if (a.ControlType!=ControlType.Button && cls!="TrayNotifyWnd" &&
                    !cls.StartsWith("WindowsForms") && !cls.Contains("Widget")) continue;
                var block=new SpanX((int)Math.Floor(r.Left),(int)Math.Ceiling(r.Right));
                if (a.AutomationId=="StartButton") start=block.Left;
                if (cls=="TrayNotifyWnd" || cls.StartsWith("SystemTray.")) hasTray=true;
                if (cls.Contains("TaskListButton")) hasApps=true;
                occupied.Add(block);
            }
        }
        double preferredWidth=Charts.DesignWidth*Charts.PanelZoom;
        if (start!=null && hasApps && hasTray && Layout.Place(new(bar.Left,bar.Right),occupied,s,preferredWidth) is {} slot)
            return new(bar,new(slot.Left,bar.Top,slot.Right-slot.Left,bar.Height),dpi,start,false);

        // Never guess the start or tray position. Keep every metric accessible above the taskbar.
        int gap=(int)Math.Ceiling(6*s);
        return new(bar,new(bar.Left+gap,bar.Top-gap-bar.Height,(int)Math.Round(preferredWidth*s),bar.Height),dpi,start,true);
    }
}
