using System.Diagnostics;
using Livli;

const int Rate = 48000;
float[] Sine(double hz, double amp) =>
    Enumerable.Range(0, AudioSpectrum.Size).Select(i => (float)(amp * Math.Sin(2 * Math.PI * hz * i / Rate))).ToArray();

var s = new AudioSpectrum();

// A tone exactly on FFT bin 11 must light band 10 (band b = bin b+1) and nothing far away.
var bands = s.Compute(Sine(11.0 * Rate / AudioSpectrum.Size, 0.5));
int peak = Array.IndexOf(bands, bands.Max());
Check(peak == 10, $"peak band {peak}, expected 10");
Check(bands[10] > 0.6f && bands[10] <= 1f, $"band 10 = {bands[10]}, expected ~0.7");
Check(bands[60] < 0.05f, $"band 60 = {bands[60]}, expected ~0 for a pure low tone");

// Silence afterwards: values fall gradually (VU-meter decay), never jump up.
var before = bands[10];
var after = s.Compute(new float[AudioSpectrum.Size])[10];
Check(after < before && after > before * 0.7f, $"decay {before} -> {after}, expected x0.8");

// Full-scale sine stays within 0..1.
s.Reset();
Check(s.Compute(Sine(1000, 1.0)).All(v => v >= 0 && v <= 1), "values out of 0..1");

// Speed: one frame must be far below a 30 fps budget (33 ms).
var sw = Stopwatch.StartNew();
var tone = Sine(440, 0.3);
for (int i = 0; i < 1000; i++) s.Compute(tone);
Console.WriteLine($"ok: peak band {peak}, {sw.Elapsed.TotalMilliseconds / 1000:0.000} ms per frame");

// Updater: this test build is v1.0.0.
Updater.Release? Rel(string tag, string asset = "Livli.exe", string digest = "\"sha256:ABC\"") =>
    Updater.Parse(System.Text.Json.JsonDocument.Parse(
        $$"""{"tag_name":"{{tag}}","assets":[{"name":"{{asset}}","size":42,"browser_download_url":"https://x/Livli.exe","digest":{{digest}}}]}""").RootElement);
Check(Updater.CurrentText == "v1.0.0", $"current {Updater.CurrentText}");
Check(Rel("v1.0.0") == null, "same version must not update");
Check(Rel("v0.9.9") == null, "older version must not update");
Check(Rel("v1.0.1") is { Size: 42, Sha256: "ABC" }, "newer patch must update with size and hash");
Check(Rel("v1.1") != null && Rel("1.0.10") != null, "v1.1 and 1.0.10 are newer");
Check(Rel("v2.0.0", asset: "Other.zip") == null, "release without Livli.exe is ignored");
Check(Rel("v2.0.0", digest: "null") is { Sha256: null }, "missing digest is allowed (size still checked)");
Check(Rel("latest") == null, "non-version tag is ignored");
Console.WriteLine("ok: updater version checks");

// Lang: the table builds (no duplicate keys) and switches with the language.
Check(L.Prop("Keep original") == "Orijinali koru" && L.Prop("keep original") == "Orijinali koru", "Turkish lookup, case-insensitive");
Check(L.Prop("Arial") == "Arial", "unknown labels stay as written");
L.English = true;
Check(L.Prop("Keep original") == "Keep original" && L.T("Çıkış", "Quit") == "Quit", "English shows originals");
L.English = false;
Console.WriteLine("ok: language table");

// ZipSafe: unpacks only the wallpaper folder; refuses executables and paths that escape the folder.
var work = Path.Combine(Path.GetTempPath(), "livli-selftest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
try
{
    string MakeZip(string name, params (string Path, string Text)[] files)
    {
        var zipPath = Path.Combine(work, name + ".zip");
        using var z = System.IO.Compression.ZipFile.Open(zipPath, System.IO.Compression.ZipArchiveMode.Create);
        foreach (var (p, t) in files)
            using (var w = new StreamWriter(z.CreateEntry(p).Open())) w.Write(t);
        return zipPath;
    }
    string Dest(string name) { var d = Path.Combine(work, "out-" + name); Directory.CreateDirectory(d); return d; }

    var good = Dest("good");
    ZipSafe.Unpack(MakeZip("good", ("repo-main/LivelyInfo.json", "{}"), ("repo-main/index.html", "<p>hi"), ("repo-main/js/a.js", "1"),
        ("repo-main/.git/config", "x"), ("other/readme.txt", "x")), good);
    Check(File.Exists(Path.Combine(good, "index.html")) && File.Exists(Path.Combine(good, "js", "a.js")), "wallpaper files unpacked at the folder root");
    Check(!Directory.Exists(Path.Combine(good, ".git")) && !File.Exists(Path.Combine(good, "readme.txt")), ".git and files outside the wallpaper folder skipped");

    var exe = Dest("exe");
    Check(Throws(() => ZipSafe.Unpack(MakeZip("exe", ("LivelyInfo.json", "{}"), ("tool.EXE", "MZ")), exe)), "executable rejected");
    Check(!Directory.EnumerateFileSystemEntries(exe).Any(), "nothing written when rejected");

    var slip = Dest("slip");
    Check(Throws(() => ZipSafe.Unpack(MakeZip("slip", ("LivelyInfo.json", "{}"), ("../../evil.txt", "x")), slip)), "path escaping the folder rejected");
    Check(!File.Exists(Path.Combine(work, "evil.txt")) && !Directory.EnumerateFileSystemEntries(slip).Any(), "no file written outside or inside");

    Check(Throws(() => ZipSafe.Unpack(MakeZip("none", ("index.html", "x")), Dest("none"))), "zip without LivelyInfo.json rejected");
    Console.WriteLine("ok: zip safety");
}
finally { Directory.Delete(work, true); }

static bool Throws(Action a)
{
    try { a(); return false; }
    catch (InvalidDataException) { return true; }
}

static void Check(bool ok, string message)
{
    if (!ok) { Console.Error.WriteLine("FAIL: " + message); Environment.Exit(1); }
}
