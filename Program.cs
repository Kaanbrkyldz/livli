using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace Livli;

static class Program
{
    public const string TrayArg = "--tray"; // used by autostart: run in the background without opening the window

    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(false, "Livli.SingleInstance");
        bool owned;
        // After an update the old copy is still shutting down: wait for it instead of handing over to it.
        try { owned = mutex.WaitOne(args.Contains(Updater.UpdatedArg) ? 20000 : 0); }
        catch (AbandonedMutexException) { owned = true; } // previous copy exited without releasing
        if (!owned)
        {
            // Already running: ask that copy to show its window.
            if (EventWaitHandle.TryOpenExisting("Livli.Show", out var show)) using (show) show.Set();
            return;
        }
        Updater.DeleteOldVersion();
        using var showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, "Livli.Show");
        ApplicationConfiguration.Initialize();
        Application.Run(new WallpaperApp(args.FirstOrDefault(a => !a.StartsWith("--")), args.Contains(TrayArg), showRequest));
        mutex.ReleaseMutex();
    }
}

record Settings(string? Source = null, int Fps = 30, bool Muted = true, bool Audio = true, string[]? Library = null, string Language = "tr",
    bool GameMode = true, bool PauseOnBattery = true)
{
    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Livli", "settings.json");

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
    }
}

sealed class HostForm : Form
{
    public HostForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        BackgroundImageLayout = ImageLayout.Stretch;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80 | 0x08000000; // WS_EX_TOOLWINDOW (no Alt+Tab) | WS_EX_NOACTIVATE
            return cp;
        }
    }
}

// One wallpaper window per monitor.
sealed class Wall(string device)
{
    public readonly string Device = device;
    public readonly HostForm Host = new();
    public readonly WebView2 Web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
    public string? FpsScriptId;
    public bool Paused;
    public bool UsesAudio; // page defines livelyAudioListener
}

sealed class WallpaperApp : ApplicationContext
{
    // Chromium features a wallpaper never needs; each one is a background process or thread.
    // CalculateNativeWinOcclusion: Chromium thinks windows behind the desktop icons are hidden and stops painting
    // them; we do our own (cheaper) pausing instead.
    const string BrowserArgs = "--disable-background-networking --disable-component-update --disable-sync " +
        "--disable-extensions --no-first-run --renderer-process-limit=1 " +
        "--disable-features=CalculateNativeWinOcclusion,Translate,msSmartScreenProtection,msWebOOUI,msPdfOOUI,AutofillServerCommunication";

    static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Livli");

    Settings settings = Settings.Load();
    readonly NotifyIcon tray;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    readonly System.Windows.Forms.Timer mouseTimer = new() { Interval = 33 }; // ~30 Hz mouse forwarding
    readonly System.Windows.Forms.Timer audioTimer = new(); // runs only while audio is captured
    readonly AudioCapture audio = new();
    readonly AudioSpectrum spectrum = new();
    readonly float[] samples = new float[AudioSpectrum.Size];
    bool sentSilence = true;
    readonly List<Wall> walls = [];
    CoreWebView2Environment? env;
    LivelyProps? props;
    MainForm? main;
    IntPtr parent;
    Point lastCursor;
    bool starting;
    DateTime nextStartAttempt; // after a failed start, wait before retrying (no balloon every second)
    string? lastStartError;

    public readonly Icon AppIcon = CreateIcon();
    public Settings Settings => settings;
    public LivelyProps? Props => props;
    public bool UserPaused { get; private set; }
    public Updater.Release? AvailableUpdate { get; set; }

    public WallpaperApp(string? source, bool startHidden, EventWaitHandle showRequest)
    {
        if (source != null)
        {
            settings = settings with { Source = source };
            settings.Save();
        }
        L.English = settings.Language == "en";
        props = LivelyProps.Load(settings.Source);
        tray = new NotifyIcon { Icon = AppIcon, Text = "Livli", Visible = true, ContextMenuStrip = new() };
        tray.ContextMenuStrip.Opening += (_, e) => { FillMenu(tray.ContextMenuStrip); e.Cancel = false; };
        tray.DoubleClick += (_, _) => ShowMain();
        // A second launch of Livli signals this event: open the window here instead of starting another copy.
        var invoker = new Control();
        invoker.CreateControl();
        ThreadPool.RegisterWaitForSingleObject(showRequest, (_, _) => invoker.BeginInvoke(ShowMain), null, -1, false);
        if (!startHidden) ShowMain();
        timer.Tick += (_, _) => Tick();
        mouseTimer.Tick += (_, _) => ForwardMouse();
        audioTimer.Interval = 1000 / settings.Fps;
        audioTimer.Tick += (_, _) => SendAudio();
        SystemEvents.DisplaySettingsChanged += (_, _) => walls.ForEach(Place);
        timer.Start();
        mouseTimer.Start();
        _ = StartAsync();
        _ = CheckUpdatesQuietlyAsync();
    }

    // One check per start; offline or GitHub errors are ignored here (the window's button reports them).
    async Task CheckUpdatesQuietlyAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(10)); // let the wallpaper start first
        Updater.DeleteOldVersion(); // right after an update the old exe was still running at startup
        try { AvailableUpdate = await Updater.CheckAsync(); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return; }
        if (AvailableUpdate is not { } u) return;
        main?.RefreshUpdate();
        tray.BalloonTipClicked += (_, _) => ShowMain();
        tray.ShowBalloonTip(8000, L.T("Livli güncellemesi var", "Livli update available"),
            L.T($"{u.Tag} hazır. Yüklemek için tıkla.", $"{u.Tag} is ready. Click to install."), ToolTipIcon.Info);
    }

    async Task StartAsync()
    {
        starting = true;
        try
        {
            parent = Desktop.GetWallpaperParent();
            if (parent == 0) return; // Explorer not ready yet; Tick retries.
            env ??= await CoreWebView2Environment.CreateAsync(null, DataDir, new CoreWebView2EnvironmentOptions(BrowserArgs));

            foreach (var screen in Screen.AllScreens)
            {
                var w = new Wall(screen.DeviceName);
                walls.Add(w);
                w.Host.Controls.Add(w.Web);
                w.Host.Show();
                Native.SetParent(w.Host.Handle, parent);
                Place(w);

                await w.Web.EnsureCoreWebView2Async(env);
                var core = w.Web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.IsMuted = settings.Muted;
                core.NavigationCompleted += async (_, e) =>
                {
                    w.UsesAudio = false;
                    if (!e.IsSuccess) return;
                    try
                    {
                        if (props?.AllScripts() is { Length: > 0 } js) await core.ExecuteScriptAsync(js);
                        w.UsesAudio = await core.ExecuteScriptAsync("typeof livelyAudioListener === 'function'") == "true";
                    }
                    // The wall can be torn down mid-navigation (Explorer restart, monitor change); an async void must not throw.
                    catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or COMException) { }
                };
                w.FpsScriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(PageScript(settings.Fps));
                LoadSource(core);
            }
            lastStartError = null;
        }
        catch (Exception ex)
        {
            nextStartAttempt = DateTime.UtcNow.AddSeconds(30);
            if (ex.Message != lastStartError) // tell once per distinct problem, not on every retry
                tray.ShowBalloonTip(5000, "Livli", L.T("Başlatılamadı: ", "Could not start: ") + ex.Message, ToolTipIcon.Error);
            lastStartError = ex.Message;
        }
        finally { starting = false; }
    }

    void Teardown()
    {
        foreach (var w in walls)
        {
            w.Web.Dispose();
            w.Host.BackgroundImage?.Dispose();
            w.Host.Dispose();
        }
        walls.Clear();
    }

    void Tick()
    {
        if (starting) return;
        // Rebuild when Explorer restarted (it destroys our child windows) or a monitor was added/removed.
        if (!Native.IsWindow(parent) || walls.Any(w => !w.Host.IsHandleCreated) ||
            !walls.Select(w => w.Device).Order().SequenceEqual(Screen.AllScreens.Select(s => s.DeviceName).Order()))
        {
            if (DateTime.UtcNow < nextStartAttempt) return;
            Teardown();
            _ = StartAsync();
            return;
        }
        var covered = Desktop.CoveredScreen();
        bool onBattery = settings.PauseOnBattery && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
        // Game mode: a true fullscreen app (game, video) on any monitor pauses every wallpaper, leaving the GPU to it.
        bool pauseAll = UserPaused || onBattery || (settings.GameMode && covered is { Fullscreen: true });
        foreach (var w in walls) _ = SetPausedAsync(w, pauseAll || covered?.Device == w.Device);
        UpdateAudio();
    }

    // Capture only while a visible wallpaper actually listens to audio.
    void UpdateAudio()
    {
        if (audio.Faulted) audio.Stop(); // output device changed: restart below on the new default device
        bool want = settings.Audio && walls.Any(w => w.UsesAudio && !w.Paused);
        if (want && !audio.Running)
        {
            try { audio.Start(); } catch (Exception) { return; } // no output device; retry next tick
            audioTimer.Start();
        }
        else if (!want && audio.Running)
        {
            audio.Stop();
            audioTimer.Stop();
            spectrum.Reset();
            sentSilence = true;
        }
    }

    void SendAudio()
    {
        float[] bands;
        if (audio.TryRead(samples))
        {
            bands = spectrum.Compute(samples);
            sentSilence = false;
        }
        else
        {
            if (sentSilence) return; // nothing playing: stay quiet after one all-zero frame
            spectrum.Reset();
            bands = new float[AudioSpectrum.Bands];
            sentSilence = true;
        }
        var json = "{\"livliAudio\":[" + string.Join(',', bands.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture))) + "]}";
        foreach (var w in walls)
            if (w.UsesAudio && !w.Paused && w.Web.CoreWebView2 is { } core) core.PostWebMessageAsJson(json);
    }

    // Called every tick without awaiting, so a resume can arrive while a pause is still capturing/suspending:
    // after each await the pause path checks w.Paused again and undoes itself if it was cancelled.
    static async Task SetPausedAsync(Wall w, bool pause)
    {
        if (pause == w.Paused || w.Web.CoreWebView2 is not { } core) return;
        w.Paused = pause;
        if (pause)
        {
            // Keep the last frame on screen as a still image, then freeze the page completely.
            using var ms = new MemoryStream();
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
            if (!w.Paused) return; // resumed meanwhile
            w.Host.BackgroundImage?.Dispose();
            using (var img = Image.FromStream(ms)) w.Host.BackgroundImage = new Bitmap(img);
            w.Web.Visible = false;
            core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            try { await core.TrySuspendAsync(); } catch (InvalidOperationException) { }
            if (!w.Paused) Resume(w, core); // resumed while suspending: the resume ran too early, redo it
        }
        else Resume(w, core);
    }

    static void Resume(Wall w, CoreWebView2 core)
    {
        core.Resume();
        core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
        w.Web.Visible = true;
        // The frozen frame is hidden behind the page again: free it (a full-screen bitmap is ~10-15 MB).
        var frame = w.Host.BackgroundImage;
        w.Host.BackgroundImage = null;
        frame?.Dispose();
    }

    void Place(Wall w)
    {
        var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == w.Device);
        if (screen == null || !w.Host.IsHandleCreated) return;
        var b = screen.Bounds;
        var r = new Native.RECT { Left = b.Left, Top = b.Top, Right = b.Right, Bottom = b.Bottom };
        Native.MapWindowPoints(0, parent, ref r, 2); // screen coords -> desktop window coords
        Native.SetWindowPos(w.Host.Handle, 0, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x0004 | 0x0010);
    }

    void LoadSource(CoreWebView2 core)
    {
        var src = settings.Source;
        if (string.IsNullOrWhiteSpace(src))
        {
            ShowMessage(core, L.T("Livli'yi açıp kütüphaneden bir duvar kağıdı seç.", "Open Livli and pick a wallpaper from the library."));
            return;
        }
        if (IsWebUrl(src)) { core.Navigate(src); return; }
        if (!Directory.Exists(src) && !File.Exists(src))
        {
            ShowMessage(core, L.T("Duvar kağıdı bulunamadı (silinmiş ya da taşınmış olabilir).<br>Livli'yi açıp yeni bir tane seç.",
                "Wallpaper not found (it may have been deleted or moved).<br>Open Livli and pick another one."));
            return;
        }

        string folder, file;
        if (Directory.Exists(src)) (folder, file) = (src, EntryFile(src));
        else (folder, file) = (Path.GetDirectoryName(src)!, Path.GetFileName(src));
        if (IsWebUrl(file)) { core.Navigate(file); return; }

        // Serve the folder over a virtual https host so fetch()/modules work like on a real site (file:// blocks them).
        core.SetVirtualHostNameToFolderMapping("livli.local", folder, CoreWebView2HostResourceAccessKind.Allow);
        core.Navigate("https://livli.local/" + string.Join('/', file.Split('/', '\\').Select(Uri.EscapeDataString)));
    }

    static void ShowMessage(CoreWebView2 core, string html) =>
        core.NavigateToString("<body style='background:#111;color:#888;font:20px sans-serif;display:grid;place-items:center;height:100vh;margin:0;text-align:center'>" +
            html + "</body>");

    static bool IsWebUrl(string s) => s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    // Lively wallpaper folders name their entry page in LivelyInfo.json.
    static string EntryFile(string dir)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "LivelyInfo.json")));
            if (doc.RootElement.TryGetProperty("FileName", out var f) && f.GetString() is { Length: > 0 } name) return name;
        }
        catch (IOException) { }
        catch (JsonException) { }
        return "index.html";
    }

    // The desktop icons sit above the page, so it never sees the mouse: we replay cursor moves as synthetic events.
    const string MouseScript = """
        window.__livliMouse = (px, py) => {
          const x = px / devicePixelRatio, y = py / devicePixelRatio, o = { clientX: x, clientY: y, screenX: x, screenY: y, bubbles: true, cancelable: true, view: window };
          const t = document.elementFromPoint(x, y) || document.body;
          if (!t) return;
          t.dispatchEvent(new PointerEvent('pointermove', { ...o, pointerId: 1, pointerType: 'mouse', isPrimary: true }));
          t.dispatchEvent(new MouseEvent('mousemove', o));
        };

        """;

    // Hands audio frames from Livli to Lively's audio callback (a web message is cheaper than running a script per frame).
    const string AudioScript = """
        window.chrome?.webview?.addEventListener('message', e => {
          if (e.data?.livliAudio && typeof window.livelyAudioListener === 'function') window.livelyAudioListener(e.data.livliAudio);
        });

        """;

    static string PageScript(int fps) => MouseScript + AudioScript + FpsScript(fps);

    void ForwardMouse()
    {
        if (!Native.GetCursorPos(out var p) || p == lastCursor) return;
        lastCursor = p;
        if (!Desktop.IsDesktopAt(p)) return; // cursor is over a normal window, not the desktop
        foreach (var w in walls)
        {
            if (w.Paused || w.Web.CoreWebView2 is not { } core) continue;
            var b = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == w.Device)?.Bounds;
            if (b is { } r && r.Contains(p)) _ = core.ExecuteScriptAsync($"window.__livliMouse && __livliMouse({p.X - r.Left},{p.Y - r.Top})");
        }
    }

    // Runs before page scripts: caps requestAnimationFrame to the chosen FPS. Most canvas/WebGL wallpapers draw
    // from rAF, so 30 instead of 60 roughly halves their CPU+GPU work. CSS animations and <video> are not affected.
    internal static string FpsScript(int fps) => fps >= 60 ? "" : $$"""
        (() => {
          const step = 1000 / {{fps}}, raf = window.requestAnimationFrame.bind(window),
                caf = window.cancelAnimationFrame.bind(window), ids = new Map();
          let last = 0, n = 0;
          window.requestAnimationFrame = cb => {
            const id = ++n;
            const tick = ts => {
              // ts === last: several callbacks in the same frame all run.
              if (ts === last || ts - last >= step - 1) { last = ts; ids.delete(id); cb(ts); }
              else ids.set(id, raf(tick));
            };
            ids.set(id, raf(tick));
            return id;
          };
          window.cancelAnimationFrame = id => { const r = ids.get(id); if (r !== undefined) { caf(r); ids.delete(id); } };
        })();
        """;

    void FillMenu(ContextMenuStrip m)
    {
        m.Items.Clear();
        m.Items.Add(new ToolStripMenuItem(L.T("Livli'yi aç", "Open Livli"), null, (_, _) => ShowMain()) { Font = new Font(m.Font, FontStyle.Bold) });
        m.Items.Add(new ToolStripMenuItem(L.T("Duraklat", "Pause"), null, (_, _) => SetUserPaused(!UserPaused)) { Checked = UserPaused });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(L.T("Çıkış", "Quit"), null, (_, _) => Quit());
    }

    public void SetLanguage(string language)
    {
        settings = settings with { Language = language };
        settings.Save();
        L.English = language == "en";
        if (main is { IsDisposed: false } old)
        {
            // Every label is built in the window's constructor: reopen it at the same place.
            var bounds = old.Bounds;
            old.BeginInvoke(() => { old.Close(); ShowMain(); main!.Bounds = bounds; });
        }
    }

    public void ShowMain()
    {
        if (main is { IsDisposed: false })
        {
            if (main.WindowState == FormWindowState.Minimized) main.WindowState = FormWindowState.Normal;
            main.Activate();
            return;
        }
        main = new MainForm(this);
        main.FormClosed += (_, _) => main = null;
        main.Show();
    }

    // Generated once so the tray and the window share a recognizable icon without shipping an .ico file.
    static Icon CreateIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 32, 32), Color.FromArgb(108, 132, 255), Color.FromArgb(214, 92, 255), 45f);
            g.FillEllipse(brush, 2, 2, 28, 28);
            using var font = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
            TextRenderer.DrawText(g, "L", font, new Rectangle(0, 0, 32, 32), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        return Icon.FromHandle(bmp.GetHicon()); // shortcut: HICON never destroyed; one icon for the app's lifetime
    }

    IEnumerable<CoreWebView2> Cores => walls.Select(w => w.Web.CoreWebView2).OfType<CoreWebView2>();

    public void SetSource(string src)
    {
        settings = settings with { Source = src };
        settings.Save();
        props = LivelyProps.Load(src);
        foreach (var core in Cores) LoadSource(core);
        main?.RefreshAll();
    }

    public void AddToLibrary(string path)
    {
        if (!(settings.Library ?? []).Contains(path, StringComparer.OrdinalIgnoreCase))
            settings = settings with { Library = [.. settings.Library ?? [], path] };
        SetSource(path); // saves settings and refreshes the window
    }

    public void RemoveFromLibrary(string path)
    {
        settings = settings with { Library = (settings.Library ?? []).Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)).ToArray() };
        settings.Save();
        main?.RefreshAll();
    }

    public void SendToPages(string js)
    {
        foreach (var core in Cores) _ = core.ExecuteScriptAsync(js);
    }

    public void ResetProps()
    {
        props?.Reset();
        props = LivelyProps.Load(settings.Source);
        foreach (var core in Cores) core.Reload(); // reload re-sends the default values
    }

    public void SetAudio(bool on)
    {
        settings = settings with { Audio = on };
        settings.Save();
        UpdateAudio();
    }

    public void SetOptimization(bool gameMode, bool pauseOnBattery)
    {
        settings = settings with { GameMode = gameMode, PauseOnBattery = pauseOnBattery };
        settings.Save();
        Tick();
    }

    public void SetUserPaused(bool on)
    {
        UserPaused = on;
        Tick();
        main?.RefreshAll();
    }

    public async Task SetFpsAsync(int fps)
    {
        settings = settings with { Fps = fps };
        settings.Save();
        audioTimer.Interval = 1000 / fps;
        foreach (var w in walls.ToList())
        {
            if (w.Web.CoreWebView2 is not { } core) continue;
            if (w.FpsScriptId != null) core.RemoveScriptToExecuteOnDocumentCreated(w.FpsScriptId);
            w.FpsScriptId = await core.AddScriptToExecuteOnDocumentCreatedAsync(PageScript(fps));
            core.Reload();
        }
    }

    public void SetMuted(bool muted)
    {
        settings = settings with { Muted = muted };
        settings.Save();
        foreach (var core in Cores) core.IsMuted = muted;
    }

    public void Quit()
    {
        timer.Stop();
        mouseTimer.Stop();
        audioTimer.Stop();
        audio.Dispose();
        main?.Close();
        tray.Visible = false;
        Teardown();
        Desktop.RepaintWallpaper();
        ExitThread();
    }
}

// Start with Windows via the per-user Run key (no admin rights needed).
static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsOn
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue("Livli") is string v && v.Contains(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue("Livli", $"\"{Environment.ProcessPath}\" {Program.TrayArg}");
        else k.DeleteValue("Livli", throwOnMissingValue: false);
    }
}

static class Desktop
{
    // The window that sits behind the desktop icons, where wallpapers live.
    public static IntPtr GetWallpaperParent()
    {
        var progman = Native.FindWindow("Progman", null);
        if (progman == 0) return 0;
        // Ask Explorer to create the WorkerW layer behind the icons.
        Native.SendMessageTimeout(progman, 0x052C, 0xD, 0x1, 0, 1000, out _);
        Native.SendMessageTimeout(progman, 0x052C, 0, 0, 0, 1000, out _);

        // Windows 11 24H2+: WorkerW is a child of Progman.
        var workerw = Native.FindWindowEx(progman, 0, "WorkerW", null);
        if (workerw != 0) return workerw;

        // Older: the top-level WorkerW right after the one holding the icons (SHELLDLL_DefView).
        Native.EnumWindows((top, _) =>
        {
            if (Native.FindWindowEx(top, 0, "SHELLDLL_DefView", null) != 0)
                workerw = Native.FindWindowEx(0, top, "WorkerW", null);
            return true;
        }, 0);
        return workerw;
    }

    // The monitor whose wallpaper the focused window hides (maximized or fullscreen), or null.
    // Fullscreen = the window covers the whole monitor, taskbar included: games, fullscreen video.
    public static (string Device, bool Fullscreen)? CoveredScreen()
    {
        var fg = Native.GetForegroundWindow();
        if (fg == 0) return null;
        // Classify by the top-level ancestor: our own wallpaper windows live inside Progman and can become the
        // foreground window (e.g. after a desktop click); they must not count as a fullscreen app.
        var cls = new StringBuilder(64);
        Native.GetClassName(Native.GetAncestor(fg, 2 /* GA_ROOT */), cls, cls.Capacity);
        if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return null;

        var screen = Screen.FromHandle(fg);
        Native.GetWindowRect(fg, out var r);
        var b = screen.Bounds;
        if (r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom) return (screen.DeviceName, true);
        return Native.IsZoomed(fg) ? (screen.DeviceName, false) : null;
    }

    // True when the window under the cursor is the desktop itself (icons layer), not an app window.
    public static bool IsDesktopAt(Point p)
    {
        var cls = new StringBuilder(64);
        Native.GetClassName(Native.WindowFromPoint(p), cls, cls.Capacity);
        return cls.ToString() is "SysListView32" or "SHELLDLL_DefView" or "WorkerW" or "Progman";
    }

    // Re-apply the normal Windows wallpaper so the desktop doesn't keep our last frame after exit.
    public static void RepaintWallpaper()
    {
        var path = new StringBuilder(260);
        Native.SystemParametersInfo(0x0073, (uint)path.Capacity, path, 0); // SPI_GETDESKWALLPAPER
        Native.SystemParametersInfo(0x0014, 0, path, 0);                   // SPI_SETDESKWALLPAPER
    }
}

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string? cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern int MapWindowPoints(IntPtr from, IntPtr to, ref RECT r, int count);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint action, uint param, StringBuilder? pv, uint winIni);
}
