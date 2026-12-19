using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using static QMonitor.Metric;

namespace QMonitor;

internal sealed class Charts(Sample[] history)
{
    const float DesignHeight=48;
    readonly Settings settings=Settings.Current;
    readonly ThemeColors colors=Settings.Current.Colors;
    readonly Sample now=history[^1];
    readonly static string[] labels=["CPU","GPU","内存","显存","上传","下载","读取","写入","CPU","GPU","主板"];

    // Column boundaries in design units for the current settings.
    public static float[] Bounds()
    {
        var columns=Settings.Current.Columns;
        var bounds=new float[columns.Count+1];
        for(int i=0;i<columns.Count;i++)
            bounds[i+1]=bounds[i]+(Settings.IsTemperature(columns[i]) ? 67 : (i==0?1.5f:5)+columns[i].Max(ContentWidth)+4);
        return bounds;
    }
    static float ContentWidth(Metric m) => m switch { Up or Down => 34, Read or Write => 40, _ => 51.5f };
    public static float DesignWidth => Bounds()[^1];
    public static double PanelZoom => Settings.Current.Zoom;
    public static int GroupAt(float x) => Array.FindIndex(Bounds(), b=>b>x)-1;
    public static float Center(int group) { var b=Bounds(); return (b[group]+b[group+1])/2; }

    Color Ink => Settings.ToColor(colors.Text);
    Color Back => Settings.ToColor(colors.Background);
    Color Tone(Metric m) => Settings.ToColor(colors.Lines[m]);

    Color RateInk(Metric metric,double bytesPerSecond)
    {
        if(!double.IsFinite(bytesPerSecond)) return Ink;
        var t=settings.Thresholds[metric];
        double mb=bytesPerSecond/1_000_000;
        if(mb>=t[2]) return Settings.ToColor(colors.RateHigh);
        if(mb>=t[1]) return Settings.ToColor(colors.RateMid);
        if(mb>=t[0]) return Settings.ToColor(colors.RateLow);
        return Ink;
    }

    static void Text(Graphics g,string text,float x,float y,float size,Color color,bool center=false,bool strong=true,bool right=false)
    {
        using var font=new Font("Microsoft YaHei UI",size,strong?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        using var brush=new SolidBrush(color);
        using var sf=new StringFormat(StringFormat.GenericTypographic)
            { Alignment=right?StringAlignment.Far:center?StringAlignment.Center:StringAlignment.Near, LineAlignment=StringAlignment.Center };
        g.DrawString(text,font,brush,x,y,sf);
    }

    // Visual thresholds only. Keep plot colors fixed so series remain identifiable.
    void Reading(Graphics g,Metric m,string text,float x,float y,float width,float size,Color normal,bool right=false,bool compact=false)
    {
        var levels=settings.Thresholds[m];
        var ink=normal;
        var value=Displayed(now[m]);
        if(value>=levels[0])
        {
            bool high=value>=levels[1];
            var fill=Settings.ToColor(high ? settings.CriticalFill : settings.WarningFill);
            ink=Settings.ToColor(high ? settings.CriticalText : settings.WarningText);
            var state=g.Save();
            float height=size*(compact?1.25f:1.56f);
            g.TranslateTransform(x-width/2,y-height/2);
            Card(g,width,height,fill,2.5f);
            g.Restore(state);
        }
        Text(g,text,right?x+width/2-1:x,y,size,ink,!right,right:right);
    }

    static void Card(Graphics g,float w,float h,Color color,float radius)
    {
        using var path=new GraphicsPath();
        float r=2*radius;
        path.AddArc(0,0,r,r,180,90);
        path.AddArc(w-r,0,r,r,270,90);
        path.AddArc(w-r,h-r,r,r,0,90);
        path.AddArc(0,h-r,r,r,90,90);
        path.CloseFigure();
        using var fill=new SolidBrush(color);
        g.FillPath(fill,path);
    }
    static Graphics Begin(Bitmap b,float w,float h)
    {
        var g=Graphics.FromImage(b);
        g.ScaleTransform(b.Width/w,b.Height/h);
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        return g;
    }

    void Plot(Graphics g,RectangleF r,Metric[] lines,bool large=false)
    {
        double min=0,max=100;
        if(Settings.Rates.Contains(lines[0]))
        {
            var peak=history.SelectMany(s=>lines.Select(m=>s[m])).Where(double.IsFinite).DefaultIfEmpty(0).Max();
            max=Math.Pow(2,Math.Ceiling(Math.Log2(Math.Max(1024,peak))));
        }
        bool temperature=Settings.Temperatures.Contains(lines[0]);
        if(temperature)
        {
            var temps=history.SelectMany(s=>lines.Select(m=>s[m])).Where(double.IsFinite).ToArray();
            min=Math.Min(30,Math.Floor(temps.DefaultIfEmpty(30).Min()/10)*10);
            max=Math.Max(90,Math.Ceiling(temps.DefaultIfEmpty(90).Max()/10)*10);
        }
        bool thin=r.Height<=5;
        using var grid=new Pen(Color.FromArgb(38,Ink),.55f);
        int steps=large?2:1;
        for(int k=large?0:1;!thin && k<=steps;k++)
        {
            float y=r.Top+k*r.Height/steps;
            g.DrawLine(grid,r.Left,y,r.Right,y);
            if(large && temperature)
                Text(g,$"{max-(max-min)*k/steps:0}°",13,y,10,Ink,false,false);
        }
        float span=settings.HistorySeconds;
        foreach(var m in lines)
        {
            var color=Tone(m);
            using var pen=new Pen(color,large?1.8f:thin?1.05f:1.25f){LineJoin=LineJoin.Round};
            using var fill=new SolidBrush(Color.FromArgb(lines.Length==1?34:16,color));
            using var dot=new SolidBrush(color);
            var pts=new List<PointF>(history.Length);
            void DrawSegment()
            {
                if(pts.Count>1)
                {
                    if(!thin && lines.Length<3) g.FillPolygon(fill,[new(pts[0].X,r.Bottom),..pts,new(pts[^1].X,r.Bottom)]);
                    g.DrawLines(pen,pts.ToArray());
                }
                else if(pts.Count==1) g.FillEllipse(dot,pts[0].X-1,pts[0].Y-1,2,2);
                pts.Clear();
            }
            foreach(var sample in history)
            {
                double value=sample[m];
                if(!double.IsFinite(value)){DrawSegment();continue;}
                float age=(float)(now.Time-sample.Time).TotalSeconds;
                float x=r.Right-r.Width*Math.Clamp(age/span,0,1);
                float y=r.Bottom-r.Height*(float)Math.Clamp((value-min)/(max-min),0,1);
                pts.Add(new(x,y));
            }
            DrawSegment();
        }
    }
    static double Displayed(double v) => Math.Round(v,MidpointRounding.AwayFromZero);
    static string Show(double v,string unit) => double.IsFinite(v)?$"{Displayed(v):0}{unit}":"—";
    static string Rate(double v,bool compact=false)
    {
        if(!double.IsFinite(v)) return "—";
        const string units="BKMGT";
        int i=0;
        while(i<units.Length-1 && v>=(compact?999.5:999.95)) {v/=1000;i++;}
        if(compact)
            return (i==0 || v>=10 ? $"{v:0}" : $"{v:0.#}") + units[i];
        return $"{v:0.#} {units[i]}{(i==0?"":"B")}/s";
    }

    public Bitmap Panel(Taskbar t,int hot)
    {
        var bounds=Bounds();
        float width=bounds[^1];
        var b=new Bitmap(t.Panel.Width,t.Panel.Height,PixelFormat.Format32bppPArgb);
        using var g=Begin(b,width,DesignHeight);
        if(t.Floating) Card(g,width,DesignHeight,Back,6);
        else g.Clear(Color.FromArgb(2,Back)); // Transparent pixels don't receive hover.
        if(hot>=0 && hot<settings.Columns.Count)
        {
            g.TranslateTransform(bounds[hot],1);
            Card(g,bounds[hot+1]-bounds[hot]-1,46,Color.FromArgb(30,Tone(Cpu)),5);
            using var line=new Pen(Tone(Cpu),2);
            float mid=(bounds[hot+1]-bounds[hot])/2;
            g.DrawLine(line,mid-6,46,mid+6,46);
            g.TranslateTransform(-bounds[hot],-1);
        }
        // The shell controls height. Use the top and bottom padding for the larger content.
        float zoom=(float)settings.Zoom;
        g.TranslateTransform(0,DesignHeight/2*(1-zoom));
        g.ScaleTransform(1,zoom);
        var muted=Settings.ToColor(colors.Label);
        using var divider=new Pen(Color.FromArgb(43,Ink),.55f);
        for(int i=1;i<bounds.Length-1;i++) g.DrawLine(divider,bounds[i],7,bounds[i],41);
        for(int col=0;col<settings.Columns.Count;col++)
        {
            var column=settings.Columns[col];
            if(Settings.IsTemperature(column))
            {
                Temperatures(g,bounds[col]);
                continue;
            }
            for(int row=0;row<column.Length;row++)
            {
                var m=column[row];
                float y=column.Length==1 ? 21 : 10.5f+row*21;
                float left=bounds[col]+(col==0?1.5f:5);
                float right=bounds[col+1]-4;
                if(Settings.Usage.Contains(m))
                {
                    Text(g,labels[(int)m],left,y,9.5f,muted);
                    var text=Show(now[m],"%");
                    Reading(g,m,text,right-14,y,29,text.Length==4?9.4f:11,Ink,right:true,compact:true);
                }
                else
                {
                    string direction=m switch { Up=>"↑",Down=>"↓",Read=>"读",_=>"写" };
                    string rate=Rate(now[m],true);
                    Text(g,direction,left-1,y,m is Up or Down?11:9.8f,Tone(m));
                    Text(g,rate,right,y,rate.Length>=4?9.2f:10.6f,RateInk(m,now[m]),right:true);
                }
                Plot(g,new(left+1,y+7.9f,right-left-2,4.4f),[m]);
            }
        }
        return b;
    }

    void Temperatures(Graphics g,float left)
    {
        for(int i=0;i<3;i++)
        {
            var m=Settings.Temperatures[i];
            float x=left+13+21*i;
            Text(g,labels[(int)m],x,9,8.2f,Tone(m),true);
            Reading(g,m,Show(now[m],"°"),x,22,20,Displayed(now[m])>=100?7.8f:10.3f,Ink,compact:true);
        }
        Plot(g,new(left+6,30,58,12),Settings.Temperatures);
    }

    static string Title(Metric[] column) => column switch
    {
        [Cpu,Ram] or [Ram,Cpu] => "处理器与内存",
        [Gpu,Vram] or [Vram,Gpu] => "显卡与显存",
        [Cpu,Gpu] or [Gpu,Cpu] => "处理器与显卡利用率",
        [Ram,Vram] or [Vram,Ram] => "内存与显存占用率",
        [Up,Down] or [Down,Up] => "网络",
        [Read,Write] or [Write,Read] => "磁盘",
        _ when Settings.IsTemperature(column) => "硬件温度",
        _ => string.Join(" 与 ",column.Select(m=>labels[(int)m]))
    };

    public Bitmap Popup(int group,int dpi)
    {
        var column=settings.Columns[group];
        var b=new Bitmap(300*dpi/96,180*dpi/96,PixelFormat.Format32bppPArgb);
        using var g=Begin(b,300,180);
        Card(g,300,180,Color.FromArgb(95,Ink),12);
        g.TranslateTransform(1,1);
        Card(g,298,178,Back,11);
        Text(g,Title(column),14,20,14,Ink);
        Text(g,$"最近 {settings.HistorySeconds} 秒",254,20,11,Ink,true,false);
        if(Settings.IsTemperature(column))
        {
            Plot(g,new(41,43,240,72),Settings.Temperatures,true);
            for(int i=0;i<3;i++)
            {
                var m=Settings.Temperatures[i];
                Text(g,labels[(int)m],44+104*i,137,12,Tone(m),true);
                Reading(g,m,Show(now[m]," °C"),44+104*i,156,68,15,Tone(m));
            }
            return b;
        }
        for(int i=0;i<column.Length;i++)
        {
            Metric m=column[i];
            float y=48+68*i;
            float plot=column.Length==1 ? 101 : 33;
            Text(g,labels[(int)m],14,y,13,Tone(m));
            if(Settings.Rates.Contains(m))
                Text(g,Rate(now[m]),228,y,13,RateInk(m,now[m]),true);
            else
            {
                Reading(g,m,Show(now[m],"%"),76,y,46,13,Tone(m));
                // Utilization rows show their device temperature; memory rows show used / total.
                if(m is Cpu or Gpu)
                {
                    var temp=m==Cpu?CpuTemp:GpuTemp;
                    Reading(g,temp,Show(now[temp]," °C"),228,y,62,12,Ink);
                }
                else
                {
                    var gb=m==Ram?now.RamGB:now.VramGB;
                    Text(g,double.IsFinite(gb)?$"{now[m]*gb/100:0.#} / {gb:0.#} GB":"—",228,y,12,Ink,true,false);
                }
            }
            Plot(g,new(15,y+16,267,plot),[m],true);
        }
        return b;
    }
}
