using System.IO.Compression;

namespace Livli;

// Unpacks a downloaded wallpaper zip into an empty folder, refusing anything that is not plain web content.
static class ZipSafe
{
    const long MaxUnpacked = 1L << 30; // 1 GB: refuse zip bombs

    // Never unpacked into the library: a wallpaper is web content, these could run code outside the browser.
    static readonly HashSet<string> Blocked = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".sys", ".com", ".scr", ".cpl", ".msi", ".msp", ".msix", ".appx", ".appinstaller", ".application",
        ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".wsf", ".wsh", ".hta", ".jar", ".lnk", ".reg", ".url",
    };

    // Extracts the folder holding LivelyInfo.json (the shallowest one) into dest. Throws InvalidDataException when unsafe.
    public static void Unpack(string zipPath, string dest)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        if (zip.Entries.FirstOrDefault(e => Blocked.Contains(Path.GetExtension(e.FullName))) is { } bad)
            throw new InvalidDataException(L.T($"Güvenlik: paket çalıştırılabilir dosya içeriyor ({bad.Name}), kurulmadı.",
                $"Security: the package contains an executable file ({bad.Name}); not installed."));
        if (zip.Entries.Sum(e => e.Length) > MaxUnpacked)
            throw new InvalidDataException(L.T("Paket çok büyük.", "The package is too large."));

        static string Name(ZipArchiveEntry e) => e.FullName.Replace('\\', '/'); // some zips use backslashes
        var info = zip.Entries.Where(e => e.Name.Equals("LivelyInfo.json", StringComparison.OrdinalIgnoreCase))
                       .OrderBy(e => Name(e).Count(c => c == '/')).FirstOrDefault()
                   ?? throw new InvalidDataException(L.T("Pakette duvar kağıdı bulunamadı (LivelyInfo.json yok).", "No wallpaper in the package (no LivelyInfo.json)."));
        var root = Name(info)[..^info.Name.Length]; // e.g. "repo-main/" or ""

        var destRoot = Path.GetFullPath(dest) + Path.DirectorySeparatorChar;
        // Check every path before writing anything, so a bad entry leaves nothing behind.
        var plan = new List<(ZipArchiveEntry Entry, string Target)>();
        foreach (var entry in zip.Entries)
        {
            var full = Name(entry);
            if (!full.StartsWith(root, StringComparison.Ordinal) || full.EndsWith('/')) continue;
            var rel = full[root.Length..];
            if (rel.Split('/').Any(part => part is ".git" or ".github")) continue;
            var target = Path.GetFullPath(Path.Combine(dest, rel));
            if (!target.StartsWith(destRoot, StringComparison.OrdinalIgnoreCase)) // "../" or absolute-path tricks
                throw new InvalidDataException(L.T("Güvenlik: paket klasör dışına yazmaya çalışıyor, kurulmadı.", "Security: the package tries to write outside its folder; not installed."));
            plan.Add((entry, target));
        }
        foreach (var (entry, target) in plan)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target);
        }
    }
}
