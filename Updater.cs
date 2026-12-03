using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Livli;

// Updates come from this repo's GitHub releases: the tag is the version (v1.2.3), the Livli.exe asset is the app.
static class Updater
{
    public const string Repo = "Kaanbrkyldz/livli";
    const string AssetName = "Livli.exe";
    public const string UpdatedArg = "--updated"; // new exe started by an update: wait for the old one to exit

    public static readonly Version Current = Normalize(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0));
    public static string CurrentText => $"v{Current.Major}.{Current.Minor}.{Current.Build}";

    public record Release(Version Version, string Tag, string Url, long Size, string? Sha256);

    static readonly HttpClient http = CreateClient();

    static HttpClient CreateClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Livli", CurrentText.TrimStart('v'))); // GitHub API requires a User-Agent
        return h;
    }

    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

    // The latest release if it is newer than this copy, otherwise null.
    public static async Task<Release?> CheckAsync()
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases/latest");
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var resp = await http.SendAsync(req);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // no release published yet
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return Parse(doc.RootElement);
    }

    internal static Release? Parse(JsonElement root)
    {
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v) || Normalize(v) <= Current) return null;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != AssetName) continue;
            var digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null; // "sha256:<hex>"
            return new(Normalize(v), tag, a.GetProperty("browser_download_url").GetString()!, a.GetProperty("size").GetInt64(),
                digest?.StartsWith("sha256:") == true ? digest[7..] : null);
        }
        return null;
    }

    // Downloads the new exe next to the running one, checks it, swaps the files and starts the new copy.
    // Windows lets a running exe be renamed (not overwritten), so: Livli.exe -> Livli.old.exe, download -> Livli.exe.
    public static async Task InstallAsync(Release r, IProgress<int> progress)
    {
        if (!string.IsNullOrEmpty(Assembly.GetExecutingAssembly().Location))
            throw new InvalidOperationException(L.T("Güncelleme yalnızca GitHub'dan indirilen Livli.exe ile çalışır (bu bir geliştirici derlemesi).",
                "Updating only works with the Livli.exe downloaded from GitHub (this is a developer build)."));

        var exe = Environment.ProcessPath!;
        var dir = Path.GetDirectoryName(exe)!;
        var tmp = Path.Combine(dir, "Livli.update.tmp");
        var old = Path.Combine(dir, "Livli.old.exe");
        try
        {
            using (var resp = await http.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(tmp);
                var buffer = new byte[81920];
                long done = 0;
                for (int n; (n = await src.ReadAsync(buffer)) > 0;)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, n));
                    done += n;
                    progress.Report((int)(done * 100 / Math.Max(1, r.Size)));
                }
            }
            if (new FileInfo(tmp).Length != r.Size) throw new InvalidDataException(L.T("İndirilen dosya eksik.", "The download is incomplete."));
            if (r.Sha256 != null)
            {
                await using var fs = File.OpenRead(tmp);
                if (!Convert.ToHexString(await SHA256.HashDataAsync(fs)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(L.T("İndirilen dosya bozuk (SHA-256 tutmuyor).", "The download is corrupt (SHA-256 mismatch)."));
            }

            File.Delete(old);
            File.Move(exe, old);
            try { File.Move(tmp, exe); }
            catch { File.Move(old, exe); throw; } // put the working version back
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        Process.Start(new ProcessStartInfo(exe, UpdatedArg) { UseShellExecute = false, WorkingDirectory = dir });
    }

    // Leftover from the previous update (it was still running when replaced).
    public static void DeleteOldVersion()
    {
        try { File.Delete(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "Livli.old.exe")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // still locked: next start
    }
}
