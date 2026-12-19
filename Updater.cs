using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace QMonitor;

internal sealed record Release(Version Version, string Tag, string Page, string Asset, string? Sha256);

// Updates the desktop app from GitHub Releases. The protected temperature reader is never touched.
internal static class Updater
{
    const string Repository = "yogurt7771/QMonitor";
    const string AppFolder = "artifacts/app/";
    public static readonly Version Current = Assembly.GetExecutingAssembly().GetName().Version is { } v
        ? new(v.Major, v.Minor, Math.Max(v.Build, 0)) : new(0, 0, 0);
    static readonly HttpClient http = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"QMonitor/{Current}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    // The newest stable release when it is newer than this build; otherwise null.
    public static async Task<Release?> Check(CancellationToken token = default)
    {
        using var response = await http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null; // Nothing published yet.
        response.EnsureSuccessStatusCode();
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
        var root = json.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v').Split('-')[0], out var version) || version <= Current) return null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (!name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase)) continue;
            var digest = asset.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            return new(version, tag, root.GetProperty("html_url").GetString() ?? "",
                asset.GetProperty("browser_download_url").GetString() ?? "",
                digest?.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) == true ? digest[7..] : null);
        }
        return null;
    }

    public static async Task Install(Release release)
    {
        var package = await http.GetByteArrayAsync(release.Asset);
        if (release.Sha256 != null && !Convert.ToHexString(SHA256.HashData(package)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("下载的更新包校验失败。");
        using var stream = new MemoryStream(package);
        Apply(stream, AppContext.BaseDirectory);
    }

    // Running files can be renamed but not overwritten, so each replaced file is kept as *.old until the next start.
    public static void Apply(Stream package, string directory)
    {
        directory = Path.GetFullPath(directory);
        var staging = Path.Combine(directory, ".update");
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        using (var zip = new ZipArchive(package))
        {
            var entries = zip.Entries.Where(e => e.Name.Length > 0 && e.FullName.Replace('\\', '/').StartsWith(AppFolder)).ToArray();
            if (!entries.Any(e => e.FullName.Replace('\\', '/') == AppFolder + "QMonitor.exe"))
                throw new InvalidDataException("更新包里没有 QMonitor.exe。");
            foreach (var entry in entries)
            {
                var target = Path.GetFullPath(Path.Combine(staging, entry.FullName.Replace('\\', '/')[AppFolder.Length..]));
                if (!target.StartsWith(staging + Path.DirectorySeparatorChar)) throw new InvalidDataException("更新包路径无效。");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target);
            }
        }
        var replaced = new List<string>();
        try
        {
            foreach (var file in Directory.GetFiles(staging, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(directory, Path.GetRelativePath(staging, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target))
                {
                    File.Move(target, target + ".old", true);
                    replaced.Add(target);
                }
                File.Move(file, target);
            }
        }
        catch
        {
            foreach (var target in replaced) File.Move(target + ".old", target, true);
            throw;
        }
        finally { Directory.Delete(staging, true); }
    }

    public static void Cleanup()
    {
        try
        {
            foreach (var old in Directory.GetFiles(AppContext.BaseDirectory, "*.old", SearchOption.AllDirectories))
                try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void Restart()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).Where(a => a != "--restart").Append("--restart");
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "QMonitor.exe"))
            { WorkingDirectory = Environment.CurrentDirectory, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        Process.Start(start);
    }
}
