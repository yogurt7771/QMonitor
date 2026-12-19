using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;
using static QMonitor.Metric;

namespace QMonitor;

internal enum Theme { System, Light, Dark }

internal sealed class ThemeColors
{
    public Dictionary<Metric,string> Lines { get; set; } = [];
    public string Text { get; set; } = "";
    public string Label { get; set; } = "";
    public string Background { get; set; } = "";
    public string RateLow { get; set; } = "";
    public string RateMid { get; set; } = "";
    public string RateHigh { get; set; } = "";
}

// User preferences, stored as JSON in %APPDATA%\QMonitor. Missing or invalid values fall back to defaults.
internal sealed class Settings
{
    public static readonly Metric[] Temperatures = [CpuTemp,GpuTemp,BoardTemp];
    public static readonly Metric[] Rates = [Up,Down,Read,Write];
    public static readonly Metric[] Usage = [Cpu,Gpu,Ram,Vram];

    public Theme Theme { get; set; } = Theme.System;
    public double Zoom { get; set; } = 1.10;
    public bool AlwaysFloat { get; set; }
    // Each column lists its rows. A column containing temperatures shows all three temperatures.
    public List<Metric[]> Columns { get; set; } = [[Cpu,Ram],[Gpu,Vram],[Up,Down],[Read,Write],[CpuTemp,GpuTemp,BoardTemp]];
    public double IntervalSeconds { get; set; } = 1;
    public int HistorySeconds { get; set; } = 30;
    public bool CheckUpdates { get; set; } = true;
    // Usage and temperatures: [orange, red]. Rates in MB/s: [green, orange, red].
    public Dictionary<Metric,double[]> Thresholds { get; set; } = new()
    {
        [Cpu]=[85,95], [Gpu]=[85,95], [Ram]=[85,95], [Vram]=[85,95],
        [CpuTemp]=[85,95], [GpuTemp]=[80,88], [BoardTemp]=[60,75],
        [Up]=[0.5,2,8], [Down]=[1,10,30], [Read]=[1,10,100], [Write]=[1,10,100],
    };
    public ThemeColors Light { get; set; } = new()
    {
        Lines = Palette("#0061C4","#A4440D","#0061C4","#A4440D","#0061C4","#A4440D","#057452","#8A43B4","#0061C4","#A4440D","#057452"),
        Text="#14212D", Label="#3F5363", Background="#FAFCFE", RateLow="#006F3F", RateMid="#A64B00", RateHigh="#BC102C",
    };
    public ThemeColors Dark { get; set; } = new()
    {
        Lines = Palette("#72BEFF","#FFAD69","#72BEFF","#FFAD69","#72BEFF","#FFAD69","#52E1AB","#CE91FF","#72BEFF","#FFAD69","#52E1AB"),
        Text="#F5F5F5", Label="#BDCDDB", Background="#222932", RateLow="#64E09C", RateMid="#FFB158", RateHigh="#FF8796",
    };
    public string WarningFill { get; set; } = "#FFAA45";
    public string WarningText { get; set; } = "#462A00";
    public string CriticalFill { get; set; } = "#B7142D";
    public string CriticalText { get; set; } = "#FFFFFF";

    static Dictionary<Metric,string> Palette(params string[] colors) =>
        Enum.GetValues<Metric>().Select((m,i)=>(m,colors[i])).ToDictionary();

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"QMonitor");
    public static string FilePath => Path.Combine(Folder,"settings.json");
    public static Settings Current { get; set; } = new();
    public static string? LoadError { get; private set; }

    static readonly JsonSerializerOptions options = new()
        { WriteIndented=true, Converters={ new JsonStringEnumConverter() } };

    public static Settings Load()
    {
        try
        {
            if(File.Exists(FilePath))
                return (JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath),options) ?? new()).Normalize();
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException)
        {
            LoadError=e.Message;
        }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var temp=FilePath+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(this,options));
        File.Move(temp,FilePath,true);
    }

    public Settings Clone() => JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(this,options),options)!.Normalize();

    public Settings Normalize()
    {
        var d=new Settings();
        Zoom=double.IsFinite(Zoom) ? Math.Clamp(Zoom,0.8,1.6) : d.Zoom;
        IntervalSeconds=double.IsFinite(IntervalSeconds) ? Math.Clamp(IntervalSeconds,0.5,10) : d.IntervalSeconds;
        HistorySeconds=Math.Clamp(HistorySeconds,10,600);
        if(!Enum.IsDefined(Theme)) Theme=d.Theme;
        Columns=(Columns ?? []).Select(c=>(c ?? []).Where(Enum.IsDefined).Distinct().ToArray())
            .Where(c=>c.Length>0)
            .Select(c=>c.Any(Temperatures.Contains) ? Temperatures : c.Take(2).ToArray())
            .ToList();
        if(Columns.Count==0) Columns=d.Columns;
        Thresholds ??= [];
        foreach(var (m,levels) in d.Thresholds)
            if(!Thresholds.TryGetValue(m,out var t) || t==null || t.Length!=levels.Length || !t.All(double.IsFinite))
                Thresholds[m]=levels;
        Light=Fill(Light,d.Light);
        Dark=Fill(Dark,d.Dark);
        WarningFill=Valid(WarningFill,d.WarningFill);
        WarningText=Valid(WarningText,d.WarningText);
        CriticalFill=Valid(CriticalFill,d.CriticalFill);
        CriticalText=Valid(CriticalText,d.CriticalText);
        return this;
    }

    static ThemeColors Fill(ThemeColors? t,ThemeColors d)
    {
        t ??= new();
        t.Lines ??= [];
        foreach(var (m,c) in d.Lines) t.Lines[m]=Valid(t.Lines.GetValueOrDefault(m),c);
        t.Text=Valid(t.Text,d.Text);
        t.Label=Valid(t.Label,d.Label);
        t.Background=Valid(t.Background,d.Background);
        t.RateLow=Valid(t.RateLow,d.RateLow);
        t.RateMid=Valid(t.RateMid,d.RateMid);
        t.RateHigh=Valid(t.RateHigh,d.RateHigh);
        return t;
    }

    static string Valid(string? value,string fallback) =>
        value is { Length: 7 } && value[0]=='#' && int.TryParse(value[1..],System.Globalization.NumberStyles.HexNumber,null,out _) ? value.ToUpperInvariant() : fallback;

    public static Color ToColor(string hex) => ColorTranslator.FromHtml(hex);
    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public bool IsDark => Theme switch
    {
        Theme.Dark => true,
        Theme.Light => false,
        _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",1) is 0
    };
    public ThemeColors Colors => IsDark ? Dark : Light;

    public static bool IsTemperature(Metric[] column) => column.Any(Temperatures.Contains);
}
