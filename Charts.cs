using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Microsoft.Win32;
using static QMonitor.Metric;

namespace QMonitor;

internal sealed class Charts(Sample[] history)
{
    internal const int DesignWidth=276;
    internal const double PanelZoom=1.10;
    readonly bool dark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",1) is 0;
    readonly Sample now=history[^1];
    // Network and disk have separate columns but share one detail popup.
    readonly static int[] columns=[0,57,117,160,209,DesignWidth];
    readonly static int[] boundaries=[columns[0],columns[1],columns[2],columns[4],columns[5]];
    readonly static Metric[][] groups=[[Cpu,Ram],[Gpu,Vram],[Up,Down,Read,Write],[CpuTemp,GpuTemp,BoardTemp]];
    readonly static string[] labels=["CPU","GPU","内存","显存","上传","下载","读取","写入","CPU","GPU","主板"];
    readonly static string[] titles=["处理器与内存","显卡与显存","网络与磁盘","硬件温度"];
    Color Ink => dark?Color.WhiteSmoke:Color.FromArgb(20,33,45);
    Color Back => dark?Color.FromArgb(34,41,50):Color.FromArgb(250,252,254);
    Color Tone(Metric m) => m switch {
        Cpu or Ram or Up or CpuTemp => dark?Color.FromArgb(114,190,255):Color.FromArgb(0,97,196),
        Gpu or Vram or Down or GpuTemp => dark?Color.FromArgb(255,173,105):Color.FromArgb(164,68,13),
        Write => dark?Color.FromArgb(206,145,255):Color.FromArgb(138,67,180),
        _ => dark?Color.FromArgb(82,225,171):Color.FromArgb(5,116,82)
    };

    Color RateInk(Metric metric,double bytesPerSecond)
    {
        if(!double.IsFinite(bytesPerSecond)) return Ink;
        var (green,orange,red)=metric switch
        {
            Up => (500_000,2_000_000,8_000_000),
            Down => (1_000_000,10_000_000,30_000_000),
            Read or Write => (1_000_000,10_000_000,100_000_000),
            _ => throw new ArgumentOutOfRangeException(nameof(metric))
        };
        if(bytesPerSecond>=red) return dark?Color.FromArgb(255,135,150):Color.FromArgb(188,16,44);
        if(bytesPerSecond>=orange) return dark?Color.FromArgb(255,177,88):Color.FromArgb(166,75,0);
        if(bytesPerSecond>=green) return dark?Color.FromArgb(100,224,156):Color.FromArgb(0,111,63);
        return Ink;
    }

    public static int GroupAt(float x) => Array.FindIndex(boundaries, b=>b>x)-1;
    public static int Center(int group) => (boundaries[group]+boundaries[group+1])/2;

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
        var (warning,critical) = m switch
        {
            CpuTemp => (85,95),
            GpuTemp => (80,88),
            BoardTemp => (60,75),
            _ => (85,95)
        };
        var ink=normal;
        var value=Displayed(now[m]);
        if(value>=warning)
        {
            bool high=value>=critical;
            var fill=high ? Color.FromArgb(183,20,45) : Color.FromArgb(255,170,69);
            ink=high ? Color.White : Color.FromArgb(70,42,0);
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
    static Graphics Begin(Bitmap b,int w,int h)
    {
        var g=Graphics.FromImage(b);
        g.ScaleTransform((float)b.Width/w,(float)b.Height/h);
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        return g;
    }

    void Plot(Graphics g,RectangleF r,Metric[] lines,bool large=false)
    {
        double min=0,max=100;
        if(lines[0] is Up or Down or Read or Write)
        {
            var peak=history.SelectMany(s=>lines.Select(m=>s[m])).Where(double.IsFinite).DefaultIfEmpty(0).Max();
            max=Math.Pow(2,Math.Ceiling(Math.Log2(Math.Max(1024,peak))));
        }
        if(lines[0]==CpuTemp)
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
            if(large && lines[0]==CpuTemp)
                Text(g,$"{max-(max-min)*k/steps:0}°",13,y,10,Ink,false,false);
        }
        foreach(var m in lines)
        {
            var color=Tone(m);
            using var pen=new Pen(color,large?1.8f:thin?1.05f:1.25f){LineJoin=LineJoin.Round};
            using var fill=new SolidBrush(Color.FromArgb(lines.Length==1?34:16,color));
            using var dot=new SolidBrush(color);
            var pts=new List<PointF>(30);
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
                float x=r.Right-r.Width*Math.Clamp(age/30,0,1);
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
        var b=new Bitmap(t.Panel.Width,t.Panel.Height,PixelFormat.Format32bppPArgb);
        using var g=Begin(b,DesignWidth,48);
        if(t.Floating) Card(g,DesignWidth,48,Back,6);
        else g.Clear(Color.FromArgb(2,Back)); // Transparent pixels don't receive hover.
        if(hot>=0)
        {
            g.TranslateTransform(boundaries[hot],1);
            Card(g,boundaries[hot+1]-boundaries[hot]-1,46,Color.FromArgb(30,Tone(Cpu)),5);
            using var line=new Pen(Tone(Cpu),2);
            float mid=Center(hot)-boundaries[hot];
            g.DrawLine(line,mid-6,46,mid+6,46);
            g.TranslateTransform(-boundaries[hot],-1);
        }
        // The shell controls height. Use the top and bottom padding for the larger content.
        g.TranslateTransform(0,24*(1-(float)PanelZoom));
        g.ScaleTransform(1,(float)PanelZoom);
        var muted=dark?Color.FromArgb(189,205,219):Color.FromArgb(63,83,99);
        using var divider=new Pen(Color.FromArgb(43,Ink),.55f);
        for(int i=1;i<columns.Length-1;i++) g.DrawLine(divider,columns[i],7,columns[i],41);
        for(int col=0;col<4;col++)
        for(int row=0;row<2;row++)
        {
            float y=10.5f+row*21;
            float left=columns[col]+(col==0?1.5f:5);
            float right=columns[col+1]-4;
            var m=col<2?groups[col][row]:(Metric)(2*col+row);
            if(col<2)
            {
                Text(g,labels[(int)m],left,y,9.5f,muted);
                var text=Show(now[m],"%");
                Reading(g,m,text,right-14,y,29,text.Length==4?9.4f:11,Ink,right:true,compact:true);
            }
            else
            {
                string direction=m switch { Up=>"↑",Down=>"↓",Read=>"读",_=>"写" };
                string rate=Rate(now[m],true);
                Text(g,direction,left-1,y,col==2?11:9.8f,Tone(m));
                Text(g,rate,right,y,rate.Length>=4?9.2f:10.6f,RateInk(m,now[m]),right:true);
            }
            Plot(g,new(left+1,y+7.9f,right-left-2,4.4f),[m]);
        }
        for(int i=0;i<3;i++)
        {
            var m=groups[3][i];
            float x=columns[4]+13+21*i;
            Text(g,labels[(int)m],x,9,8.2f,Tone(m),true);
            Reading(g,m,Show(now[m],"°"),x,22,20,Displayed(now[m])>=100?7.8f:10.3f,Ink,compact:true);
        }
        Plot(g,new(215,30,58,12),groups[3]);
        return b;
    }

    public Bitmap Popup(int group,int dpi)
    {
        var b=new Bitmap(300*dpi/96,180*dpi/96,PixelFormat.Format32bppPArgb);
        using var g=Begin(b,300,180);
        Card(g,300,180,Color.FromArgb(95,Ink),12);
        g.TranslateTransform(1,1);
        Card(g,298,178,Back,11);
        Text(g,titles[group],14,20,14,Ink);
        Text(g,"最近 30 秒",254,20,11,Ink,true,false);
        if(group<2)
        {
            for(int i=0;i<2;i++)
            {
                Metric m=groups[group][i];
                float y=48+68*i;
                Text(g,labels[(int)m],14,y,13,Tone(m));
                Reading(g,m,Show(now[m],"%"),76,y,46,13,Tone(m));
                // Utilization rows show their device temperature; memory rows show used / total.
                if(i==0)
                {
                    var temp=group==0?CpuTemp:GpuTemp;
                    Reading(g,temp,Show(now[temp]," °C"),228,y,62,12,Ink);
                }
                else
                {
                    var gb=group==0?now.RamGB:now.VramGB;
                    Text(g,double.IsFinite(gb)?$"{now[m]*gb/100:0.#} / {gb:0.#} GB":"—",228,y,12,Ink,true,false);
                }
                Plot(g,new(15,y+16,267,33),[m],true);
            }
        }
        else if(group==2)
        {
            for(int i=0;i<2;i++)
            {
                Text(g,i==0?"网络":"磁盘",14,56+i*44,12,Ink);
                Plot(g,new(54,39+44*i,229,34),i==0?[Up,Down]:[Read,Write],true);
            }
            for(int i=0;i<4;i++)
            {
                Metric m=groups[2][i];
                float x=15+140*(i%2), y=135+22*(i/2);
                Text(g,labels[(int)m],x,y,12,Tone(m));
                Text(g,Rate(now[m]),x+31,y,12,RateInk(m,now[m]));
            }
        }
        else
        {
            Plot(g,new(41,43,240,72),groups[3],true);
            for(int i=0;i<3;i++)
            {
                var m=groups[3][i];
                Text(g,labels[(int)m],44+104*i,137,12,Tone(m),true);
                Reading(g,m,Show(now[m]," °C"),44+104*i,156,68,15,Tone(m));
            }
        }
        return b;
    }
}
