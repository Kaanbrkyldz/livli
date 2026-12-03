using System.Net.Http.Headers;
using System.Text.Json;

namespace Livli;

record GalleryItem(string Title, string Author, string License, string Description, string Preview, string Download, double SizeMb, string Source,
    string? DescriptionEn = null);

// "Keşfet": a curated list kept in this repo's catalog.json (editable without shipping a new Livli),
// each entry pointing at the author's own GitHub download.
static class Gallery
{
    static readonly string CatalogUrl = $"https://raw.githubusercontent.com/{Updater.Repo}/main/catalog.json";

    static readonly HttpClient http = CreateClient();

    static HttpClient CreateClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Livli", Updater.CurrentText.TrimStart('v')));
        return h;
    }

    public static async Task<List<GalleryItem>> LoadAsync()
    {
        using var doc = JsonDocument.Parse(await http.GetStringAsync(CatalogUrl));
        return doc.RootElement.GetProperty("wallpapers").Deserialize<List<GalleryItem>>() ?? [];
    }

    public static async Task<Image?> PreviewAsync(string url)
    {
        try { return WallpaperCard.FitCover(await http.GetByteArrayAsync(url)); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException) { return null; }
    }

    // Downloads the zip, then ZipSafe checks and unpacks it into a new library folder. Returns that folder.
    public static async Task<string> InstallAsync(GalleryItem item, IProgress<int> progress)
    {
        if (!Uri.TryCreate(item.Download, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException(L.T("Geçersiz indirme adresi.", "Invalid download address."));

        var tmp = Path.Combine(Path.GetTempPath(), $"livli-{Guid.NewGuid():N}.zip");
        string? dest = null;
        try
        {
            using (var resp = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? (long)(item.SizeMb * 1024 * 1024);
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(tmp);
                var buffer = new byte[81920];
                long done = 0;
                for (int n; (n = await src.ReadAsync(buffer)) > 0;)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, n));
                    done += n;
                    if (total > 0) progress.Report((int)Math.Min(99, done * 100 / total));
                }
            }
            dest = Library.NewFolder(item.Title);
            await Task.Run(() => ZipSafe.Unpack(tmp, dest)); // big packages: keep the window responsive
            // Remember where it came from: the gallery recognizes it as installed even if the package's own title differs.
            File.WriteAllText(Path.Combine(dest, Library.OriginFile), item.Download);
            progress.Report(100);
            return dest;
        }
        catch
        {
            if (dest != null && Directory.Exists(dest)) Directory.Delete(dest, true); // no half-installed wallpaper
            throw;
        }
        finally
        {
            File.Delete(tmp);
        }
    }
}
