using System.Net;
using System.Text.Json;

namespace Livli;

// Turns a video, GIF or picture into a Lively-style wallpaper folder in Livli's library:
// <Library>\<name>\media.<ext> + index.html (fills the screen, like CSS "cover") + LivelyInfo.json.
static class MediaWallpaper
{
    static readonly string[] Videos = [".mp4", ".webm", ".m4v"];
    static readonly string[] Images = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif"];
    public static readonly string[] Extensions = [.. Videos, .. Images];

    public static bool IsMedia(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static string Create(string file)
    {
        var ext = Path.GetExtension(file).ToLowerInvariant();
        var title = Path.GetFileNameWithoutExtension(file);
        var dir = Library.NewFolder(title);
        try
        {
            var media = "media" + ext; // fixed name: no escaping issues in the page
            File.Copy(file, Path.Combine(dir, media));
            bool video = Videos.Contains(ext);
            // Muted + loop + playsinline: autoplay is allowed and the GPU's video decoder does the work.
            var element = video
                ? $"<video src=\"{media}\" autoplay loop muted playsinline disablepictureinpicture></video>"
                : $"<img src=\"{media}\" alt=\"\">";
            File.WriteAllText(Path.Combine(dir, "index.html"),
                "<!doctype html><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(title) + "</title>" +
                "<style>html,body{margin:0;height:100%;background:#000;overflow:hidden}" +
                "video,img{width:100%;height:100%;object-fit:cover;display:block}</style>" + element);
            File.WriteAllText(Path.Combine(dir, "LivelyInfo.json"), JsonSerializer.Serialize(new
            {
                AppVersion = "1.0", Title = title, Desc = video ? "Video" : "Image", Author = "",
                Type = 1, FileName = "index.html", Thumbnail = video ? null : media,
            }));
            return dir;
        }
        catch
        {
            Directory.Delete(dir, true); // don't leave a half-made wallpaper in the library
            throw;
        }
    }
}
