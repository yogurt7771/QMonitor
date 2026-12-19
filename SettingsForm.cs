using System.Diagnostics;
using static QMonitor.Metric;

namespace QMonitor;

// Every change is previewed live on the panel. Cancel restores the settings the window opened with.
internal sealed class SettingsForm : Form
{
    static readonly string[] names=["CPU 利用率","GPU 利用率","内存占用","显存占用","网络上传","网络下载","磁盘读取","磁盘写入","CPU 温度","GPU 温度","主板温度"];
    static readonly Metric[] rowMetrics=[Cpu,Gpu,Ram,Vram,Up,Down,Read,Write];
    const string TemperatureColumn="温度（CPU / GPU / 主板）", NoMetric="（无）";
    readonly Action changed;
    readonly Settings original=Settings.Current.Clone();
    Settings edit;
    readonly TabControl tabs=new(){ Dock=DockStyle.Fill };
    bool saved;

    public SettingsForm(Action changed)
    {
        this.changed=changed;
        edit=Settings.Current=original.Clone();
        Text="QMonitor 设置";
        Font=new Font("Microsoft YaHei UI",9f);
        AutoScaleMode=AutoScaleMode.None; // Sizes below are scaled by S() for the window's DPI.
        StartPosition=FormStartPosition.CenterScreen;
        ClientSize=new(S(660),S(700));
        MinimumSize=new(S(560),S(480));
        ShowIcon=false;
        var buttons=new FlowLayoutPanel { Dock=DockStyle.Bottom, FlowDirection=FlowDirection.RightToLeft, AutoSize=true, Padding=new(S(8)) };
        var ok=new Button { Text="确定", AutoSize=true, MinimumSize=new(S(88),S(32)) };
        var cancel=new Button { Text="取消", AutoSize=true, MinimumSize=new(S(88),S(32)), DialogResult=DialogResult.Cancel };
        var reset=new Button { Text="全部恢复默认", AutoSize=true, MinimumSize=new(S(88),S(32)) };
        ok.Click+=(_,_)=>
        {
            try { edit.Save(); }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this,$"无法保存设置：{e.Message}","QMonitor",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return;
            }
            saved=true;
            Close();
        };
        cancel.Click+=(_,_)=>Close();
        reset.Click+=(_,_)=>{ edit=Settings.Current=new Settings(); Changed(); Build(); };
        buttons.Controls.AddRange([ok,cancel,reset]);
        AcceptButton=ok;
        CancelButton=cancel;
        Controls.Add(tabs);
        Controls.Add(buttons);
        Build();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if(!saved)
        {
            Settings.Current=original;
            changed();
        }
        base.OnFormClosed(e);
    }

    void Changed() => changed();
    int S(int value) => (int)Math.Round(value*DeviceDpi/96.0);

    void Build()
    {
        int selected=Math.Max(tabs.SelectedIndex,0);
        tabs.TabPages.Clear();
        tabs.TabPages.Add(Page("布局",LayoutRows));
        tabs.TabPages.Add(Page("提示阈值",ThresholdRows));
        tabs.TabPages.Add(Page("颜色",ColorRows));
        tabs.TabPages.Add(Page("常规",GeneralRows));
        tabs.SelectedIndex=Math.Min(selected,tabs.TabCount-1);
    }

    TabPage Page(string title,Action<TableLayoutPanel> fill)
    {
        var table=new TableLayoutPanel { Dock=DockStyle.Top, AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink, Padding=new(S(12),S(8),S(12),S(8)) };
        fill(table);
        var page=new TabPage(title) { AutoScroll=true, UseVisualStyleBackColor=true };
        page.Controls.Add(table);
        return page;
    }

    Label Caption(string text,bool header=false) => new()
    {
        Text=text, AutoSize=true, Anchor=AnchorStyles.Left, Margin=new(S(3),S(header?12:6),S(12),S(6)),
        Font=header ? new Font("Microsoft YaHei UI",10f,FontStyle.Bold) : null
    };

    void Section(TableLayoutPanel t,string title,string? note=null)
    {
        t.Controls.Add(Caption(title,true));
        t.SetColumnSpan(t.Controls[^1],Math.Max(t.ColumnCount,1));
        if(note!=null)
        {
            var label=new Label { Text=note, AutoSize=true, ForeColor=SystemColors.GrayText, Margin=new(S(3),0,S(3),S(6)), MaximumSize=new(S(580),0) };
            t.Controls.Add(label);
            t.SetColumnSpan(label,Math.Max(t.ColumnCount,1));
        }
    }

    NumericUpDown Number(double value,double min,double max,int decimals,Action<double> set,double step=1)
    {
        var box=new NumericUpDown
        {
            DecimalPlaces=decimals, Minimum=(decimal)min, Maximum=(decimal)max, Increment=(decimal)step,
            Value=(decimal)Math.Clamp(value,min,max), Width=S(96), Anchor=AnchorStyles.Left, TextAlign=HorizontalAlignment.Right
        };
        box.ValueChanged+=(_,_)=>{ set((double)box.Value); Changed(); };
        return box;
    }

    ComboBox Choice(string[] items,int index,Action<int> set,int width=200)
    {
        var box=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Width=S(width), Anchor=AnchorStyles.Left };
        box.Items.AddRange(items);
        box.SelectedIndex=Math.Clamp(index,0,items.Length-1);
        box.SelectedIndexChanged+=(_,_)=>{ set(box.SelectedIndex); Changed(); };
        return box;
    }

    Button Swatch(Func<string> get,Action<string> set)
    {
        var button=new Button { Width=S(96), Height=S(28), FlatStyle=FlatStyle.Flat, Anchor=AnchorStyles.Left, Cursor=Cursors.Hand };
        void Show()
        {
            var c=Settings.ToColor(get());
            button.BackColor=c;
            button.ForeColor=c.GetBrightness()>0.55 ? Color.Black : Color.White;
            button.Text=get();
            button.FlatAppearance.BorderColor=SystemColors.ControlDark;
        }
        Show();
        button.Click+=(_,_)=>
        {
            using var dialog=new ColorDialog { Color=Settings.ToColor(get()), FullOpen=true, AnyColor=true };
            if(dialog.ShowDialog(this)!=DialogResult.OK) return;
            set(Settings.ToHex(dialog.Color));
            Show();
            Changed();
        };
        return button;
    }

    void Row(TableLayoutPanel t,string label,params Control[] controls)
    {
        t.Controls.Add(Caption(label));
        foreach(var c in controls) t.Controls.Add(c);
        for(int i=1+controls.Length;i<t.ColumnCount;i++) t.Controls.Add(new Label { AutoSize=true });
    }

    // ---------- 布局 ----------
    void LayoutRows(TableLayoutPanel t)
    {
        t.ColumnCount=2;
        Section(t,"面板列","从左到右排列。每列最多两行读数；选择「温度」的列显示 CPU、GPU、主板三项温度。");
        var columns=new TableLayoutPanel { AutoSize=true, ColumnCount=6, Margin=new(0) };
        t.Controls.Add(columns);
        t.SetColumnSpan(columns,2);
        void Rebuild()
        {
            columns.SuspendLayout();
            columns.Controls.Clear();
            string[] tops=[..rowMetrics.Select(m=>names[(int)m]),TemperatureColumn];
            string[] bottoms=[NoMetric,..rowMetrics.Select(m=>names[(int)m])];
            for(int i=0;i<edit.Columns.Count;i++)
            {
                int index=i;
                var column=edit.Columns[i];
                bool temps=Settings.IsTemperature(column);
                columns.Controls.Add(Caption($"第 {i+1} 列"));
                var top=Choice(tops,temps?tops.Length-1:Array.IndexOf(rowMetrics,column[0]),k=>
                {
                    var bottom=edit.Columns[index].Length>1 && !Settings.IsTemperature(edit.Columns[index]) ? edit.Columns[index][1] : (Metric?)null;
                    edit.Columns[index]=k==rowMetrics.Length ? Settings.Temperatures
                        : bottom is {} b && b!=rowMetrics[k] ? [rowMetrics[k],b] : [rowMetrics[k]];
                    BeginInvoke(Rebuild);
                },230);
                var under=Choice(bottoms,temps||column.Length<2?0:Array.IndexOf(rowMetrics,column[1])+1,k=>
                {
                    var first=edit.Columns[index][0];
                    edit.Columns[index]=k==0 || rowMetrics[k-1]==first ? [first] : [first,rowMetrics[k-1]];
                    BeginInvoke(Rebuild);
                },160);
                under.Enabled=!temps;
                columns.Controls.Add(top);
                columns.Controls.Add(under);
                columns.Controls.Add(Tool("↑",i>0,()=>Swap(index,index-1)));
                columns.Controls.Add(Tool("↓",i<edit.Columns.Count-1,()=>Swap(index,index+1)));
                columns.Controls.Add(Tool("✕",edit.Columns.Count>1,()=>{ edit.Columns.RemoveAt(index); Changed(); BeginInvoke(Rebuild); }));
            }
            columns.ResumeLayout();
        }
        void Swap(int a,int b)
        {
            (edit.Columns[a],edit.Columns[b])=(edit.Columns[b],edit.Columns[a]);
            Changed();
            BeginInvoke(Rebuild);
        }
        Button Tool(string text,bool enabled,Action act)
        {
            var b=new Button { Text=text, Width=S(34), Height=S(28), Enabled=enabled, Anchor=AnchorStyles.Left };
            b.Click+=(_,_)=>act();
            return b;
        }
        Rebuild();
        var actions=new FlowLayoutPanel { AutoSize=true, Margin=new(0,S(4),0,0) };
        var add=new Button { Text="添加一列", AutoSize=true };
        add.Click+=(_,_)=>{ if(edit.Columns.Count<8){ edit.Columns.Add([Cpu]); Changed(); Rebuild(); } };
        var device=new Button { Text="按设备分组", AutoSize=true };
        device.Click+=(_,_)=>{ edit.Columns=new Settings().Columns; Changed(); Rebuild(); };
        var kind=new Button { Text="按用量 / 占用分组", AutoSize=true };
        kind.Click+=(_,_)=>{ edit.Columns=[[Cpu,Gpu],[Ram,Vram],[Up,Down],[Read,Write],Settings.Temperatures]; Changed(); Rebuild(); };
        actions.Controls.AddRange([add,device,kind]);
        t.Controls.Add(actions);
        t.SetColumnSpan(actions,2);

        Section(t,"显示");
        Row(t,"内容缩放（%）",Number(edit.Zoom*100,80,160,0,v=>edit.Zoom=v/100,5));
        Row(t,"位置",Choice(["自动嵌入任务栏空位","始终浮在任务栏上方"],edit.AlwaysFloat?1:0,k=>edit.AlwaysFloat=k==1));
        Row(t,"主题",Choice(["跟随系统","浅色","深色"],(int)edit.Theme,k=>edit.Theme=(Theme)k));
    }

    // ---------- 提示阈值 ----------
    void ThresholdRows(TableLayoutPanel t)
    {
        t.ColumnCount=4;
        Section(t,"占用率（%）","达到第一个值显示橙底，达到第二个值显示红底。按四舍五入后的整数判断。");
        Header(t,"橙底","红底","");
        foreach(var m in Settings.Usage) Levels(t,m,0,100,0,1);
        Section(t,"温度（°C）");
        Header(t,"橙底","红底","");
        foreach(var m in Settings.Temperatures) Levels(t,m,0,150,0,1);
        Section(t,"速率（MB/s）","数字依次变为绿色、橙色、红色；低于绿色档时使用普通字色。1 MB/s = 1,000,000 字节/秒。");
        Header(t,"绿","橙","红");
        foreach(var m in Settings.Rates) Levels(t,m,0,100000,2,0.5);
    }

    void Header(TableLayoutPanel t,params string[] titles)
    {
        t.Controls.Add(new Label { AutoSize=true });
        foreach(var title in titles) t.Controls.Add(new Label { Text=title, AutoSize=true, ForeColor=SystemColors.GrayText, Margin=new(S(3),S(4),S(3),0) });
    }

    void Levels(TableLayoutPanel t,Metric m,double min,double max,int decimals,double step)
    {
        var levels=edit.Thresholds[m];
        Row(t,names[(int)m],[..levels.Select((v,i)=>(Control)Number(v,min,max,decimals,x=>edit.Thresholds[m][i]=x,step))]);
    }

    // ---------- 颜色 ----------
    void ColorRows(TableLayoutPanel t)
    {
        t.ColumnCount=3;
        Section(t,"曲线与标签","每个指标的曲线、方向符号和详情标签使用同一颜色。");
        Header(t,"浅色主题","深色主题");
        foreach(var m in Enum.GetValues<Metric>())
            Row(t,names[(int)m],Swatch(()=>edit.Light.Lines[m],v=>edit.Light.Lines[m]=v),Swatch(()=>edit.Dark.Lines[m],v=>edit.Dark.Lines[m]=v));
        Section(t,"文字与背景");
        Header(t,"浅色主题","深色主题");
        Pair(t,"读数文字",c=>c.Text,(c,v)=>c.Text=v);
        Pair(t,"标签文字",c=>c.Label,(c,v)=>c.Label=v);
        Pair(t,"浮动时背景",c=>c.Background,(c,v)=>c.Background=v);
        Pair(t,"速率 · 绿档",c=>c.RateLow,(c,v)=>c.RateLow=v);
        Pair(t,"速率 · 橙档",c=>c.RateMid,(c,v)=>c.RateMid=v);
        Pair(t,"速率 · 红档",c=>c.RateHigh,(c,v)=>c.RateHigh=v);
        Section(t,"占用率与温度提示","两种主题共用。");
        Header(t,"底色","文字");
        Row(t,"橙底提示",Swatch(()=>edit.WarningFill,v=>edit.WarningFill=v),Swatch(()=>edit.WarningText,v=>edit.WarningText=v));
        Row(t,"红底提示",Swatch(()=>edit.CriticalFill,v=>edit.CriticalFill=v),Swatch(()=>edit.CriticalText,v=>edit.CriticalText=v));
    }

    void Pair(TableLayoutPanel t,string label,Func<ThemeColors,string> get,Action<ThemeColors,string> set) =>
        Row(t,label,Swatch(()=>get(edit.Light),v=>set(edit.Light,v)),Swatch(()=>get(edit.Dark),v=>set(edit.Dark,v)));

    // ---------- 常规 ----------
    void GeneralRows(TableLayoutPanel t)
    {
        t.ColumnCount=2;
        Section(t,"采样");
        Row(t,"采样间隔（秒）",Number(edit.IntervalSeconds,0.5,10,1,v=>edit.IntervalSeconds=v,0.5));
        Row(t,"曲线时长（秒）",Number(edit.HistorySeconds,10,600,0,v=>edit.HistorySeconds=(int)v,10));
        Section(t,"更新");
        var check=new CheckBox { Text="启动后和每天自动检查 GitHub 上的新版本", Checked=edit.CheckUpdates, AutoSize=true, Margin=new(S(3),S(6),S(3),S(6)) };
        check.CheckedChanged+=(_,_)=>{ edit.CheckUpdates=check.Checked; Changed(); };
        t.Controls.Add(check);
        t.SetColumnSpan(check,2);
        Row(t,"当前版本",new Label { Text=$"v{Updater.Current}", AutoSize=true, Anchor=AnchorStyles.Left });
        Section(t,"设置文件");
        var link=new LinkLabel { Text=Settings.FilePath, AutoSize=true, Margin=new(S(3),S(6),S(3),S(6)) };
        link.LinkClicked+=(_,_)=>
        {
            Directory.CreateDirectory(Settings.Folder);
            Process.Start(new ProcessStartInfo(Settings.Folder) { UseShellExecute=true });
        };
        t.Controls.Add(link);
        t.SetColumnSpan(link,2);
    }
}
