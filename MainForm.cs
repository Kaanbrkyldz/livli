using System.Drawing.Drawing2D;
using System.Text.Json;

namespace Livli;

record LibraryItem(string Path, string Title, string? Thumbnail, bool UserAdded, string? Origin = null);

// Wallpapers shown in the window: ones the user added + everything installed in Lively's library.
static class Library
{
    // Livli's own wallpaper folder (downloads, imported videos/pictures); always scanned.
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Livli", "Library");
    public const string OriginFile = ".livli-origin"; // download URL of a wallpaper installed from the gallery

    // A new, empty, not-yet-used folder in Dir named after the wallpaper.
    public static string NewFolder(string title)
    {
        var safe = string.Concat(title.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim().TrimEnd('.');
        if (safe.Length == 0) safe = "Wallpaper";
        if (safe.Length > 60) safe = safe[..60].Trim();
        var dir = Path.Combine(Dir, safe);
        for (int i = 2; Directory.Exists(dir) || File.Exists(dir); i++) dir = Path.Combine(Dir, $"{safe} ({i})");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static bool SamePath(string? a, string? b)
    {
        if (a == null || b == null) return false;
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); // URLs and odd strings
        }
    }

    public static List<LibraryItem> Load(IEnumerable<string> userPaths) =>
    [
        .. userPaths.Where(p => File.Exists(p) || Directory.Exists(p)).Select(p => Describe(p, true)),
        .. LivelyFolders().Where(p => !userPaths.Contains(p, StringComparer.OrdinalIgnoreCase)).Select(p => Describe(p, false)),
    ];

    static IEnumerable<string> LivelyFolders()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roots = new List<string> { Path.Combine(local, "Lively Wallpaper") }; // installer version
        var packages = Path.Combine(local, "Packages"); // Microsoft Store version
        if (Directory.Exists(packages))
            roots.AddRange(Directory.GetDirectories(packages, "*LivelyWallpaper*").Select(p => Path.Combine(p, "LocalCache", "Local", "Lively Wallpaper")));
        var folders = roots.Select(r => Path.Combine(r, "Library", "wallpapers")).Append(Dir); // + Livli's own downloads
        return folders.Where(Directory.Exists).SelectMany(Directory.GetDirectories);
    }

    static LibraryItem Describe(string path, bool user)
    {
        if (!Directory.Exists(path)) return new(path, Path.GetFileNameWithoutExtension(path), null, user);
        string title = Path.GetFileName(path);
        string? thumb = null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(path, "LivelyInfo.json")));
            if (doc.RootElement.TryGetProperty("Title", out var t) && t.GetString() is { Length: > 0 } s) title = s;
            if (doc.RootElement.TryGetProperty("Thumbnail", out var th) && th.GetString() is { Length: > 0 } f) thumb = Path.Combine(path, f);
        }
        catch (IOException) { }
        catch (JsonException) { }
        if (thumb == null || !File.Exists(thumb))
            thumb = new[] { "thumbnail.jpg", "thumbnail.png", "preview.jpg", "preview.gif" }.Select(f => Path.Combine(path, f)).FirstOrDefault(File.Exists);
        var originFile = Path.Combine(path, OriginFile);
        var origin = File.Exists(originFile) ? File.ReadAllText(originFile).Trim() : null;
        return new(path, title, thumb, user, origin);
    }
}

static class Theme
{
    public static readonly Color Bg = Color.FromArgb(17, 17, 22), Surface = Color.FromArgb(26, 26, 33), Raised = Color.FromArgb(38, 38, 48),
        Hover = Color.FromArgb(48, 48, 61), Line = Color.FromArgb(44, 44, 55), Accent = Color.FromArgb(124, 108, 255),
        Accent2 = Color.FromArgb(214, 92, 255), Text = Color.FromArgb(236, 236, 242), Muted = Color.FromArgb(142, 142, 160);

    public static readonly string FontName = FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // Dark caption bar + border on Windows 11 (attributes are ignored on older Windows).
    public static void DarkTitleBar(IntPtr hwnd)
    {
        int on = 1, caption = ColorTranslator.ToWin32(Bg), text = ColorTranslator.ToWin32(Text), border = ColorTranslator.ToWin32(Line);
        Native.DwmSetWindowAttribute(hwnd, 20, ref on, 4);      // DWMWA_USE_IMMERSIVE_DARK_MODE
        Native.DwmSetWindowAttribute(hwnd, 34, ref border, 4);  // DWMWA_BORDER_COLOR
        Native.DwmSetWindowAttribute(hwnd, 35, ref caption, 4); // DWMWA_CAPTION_COLOR
        Native.DwmSetWindowAttribute(hwnd, 36, ref text, 4);    // DWMWA_TEXT_COLOR
    }

    // Dark look for stock WinForms controls (they don't follow the parent's colors on their own).
    public static void Apply(Control root)
    {
        foreach (Control c in root.Controls)
        {
            switch (c)
            {
                case Button b when b.Tag as string != "color":
                    bool primary = b.Tag as string == "primary";
                    b.FlatStyle = FlatStyle.Flat;
                    b.BackColor = primary ? Accent : Raised;
                    b.ForeColor = Color.White;
                    b.FlatAppearance.BorderSize = 0;
                    b.FlatAppearance.MouseOverBackColor = primary ? Accent2 : Hover;
                    b.FlatAppearance.MouseDownBackColor = Accent;
                    b.Cursor = Cursors.Hand;
                    break;
                case ComboBox cb:
                    cb.FlatStyle = FlatStyle.Flat;
                    cb.BackColor = Raised;
                    cb.ForeColor = Text;
                    cb.DrawMode = DrawMode.OwnerDrawFixed; // DropDownList ignores BackColor unless we draw the items
                    cb.ItemHeight = 22;
                    cb.DrawItem -= DrawComboItem;
                    cb.DrawItem += DrawComboItem;
                    DarkScrollbars(cb);
                    break;
                case CheckBox ch:
                    ch.FlatStyle = FlatStyle.Flat;
                    ch.FlatAppearance.BorderColor = Muted;
                    ch.FlatAppearance.CheckedBackColor = Accent;
                    ch.FlatAppearance.MouseOverBackColor = Raised;
                    ch.Cursor = Cursors.Hand;
                    break;
                case TextBox t:
                    t.BorderStyle = BorderStyle.FixedSingle;
                    t.BackColor = Raised;
                    t.ForeColor = Text;
                    break;
                case TrackBar tb:
                    tb.BackColor = tb.Parent?.BackColor ?? Surface;
                    break;
            }
            if (c is ScrollableControl { AutoScroll: true }) DarkScrollbars(c);
            Apply(c);
        }
    }

    // Mouse wheel over a slider/dropdown scrolls the settings list instead of silently changing the value.
    // Returns true when the wheel message was handled here.
    public static bool ForwardWheel(Control c, Message m)
    {
        if (m.Msg != 0x020A) return false; // WM_MOUSEWHEEL
        for (var p = c.Parent; p != null; p = p.Parent)
        {
            if (p is ScrollableControl { AutoScroll: true } s && s.VerticalScroll.Visible)
            {
                int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
                s.AutoScrollPosition = new Point(0, -s.AutoScrollPosition.Y - delta / 2);
                break;
            }
        }
        return true;
    }

    static void DarkScrollbars(Control c)
    {
        if (c.IsHandleCreated) Native.SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
        else c.HandleCreated += (_, _) => Native.SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
    }

    static void DrawComboItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox cb || e.Index < 0) return;
        bool highlighted = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        using var bg = new SolidBrush(highlighted ? Accent : Raised);
        e.Graphics.FillRectangle(bg, e.Bounds);
        var r = e.Bounds;
        r.Inflate(-6, 0);
        TextRenderer.DrawText(e.Graphics, cb.GetItemText(cb.Items[e.Index]), cb.Font, r, Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    // Context menus in the window's colors.
    public static readonly ToolStripRenderer MenuRenderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false };

    sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Raised;
        public override Color ImageMarginGradientBegin => Raised;
        public override Color ImageMarginGradientMiddle => Raised;
        public override Color ImageMarginGradientEnd => Raised;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Accent;
        public override Color MenuItemSelected => Hover;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Line;
    }
}

// Dropdown drawn entirely by us: the stock one keeps a light-gray arrow button even in flat style.
sealed class DarkCombo : ComboBox
{
    bool hover;

    public DarkCombo()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 24;
        Width = 180;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }

    protected override void WndProc(ref Message m)
    {
        // Check the message first: DroppedDown sends CB_GETDROPPEDSTATE to this window, so asking it for every
        // message would recurse forever (stack overflow).
        if (m.Msg == 0x020A && !DroppedDown && Theme.ForwardWheel(this, m)) return;
        base.WndProc(ref m);
        if (m.Msg == 0x000F) PaintBox(); // WM_PAINT: draw over the native box
    }

    void PaintBox()
    {
        using var g = Graphics.FromHwnd(Handle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = ClientRectangle;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        using var shape = Theme.Round(new RectangleF(0.5f, 0.5f, r.Width - 1.5f, r.Height - 1.5f), 6);
        using (var fill = new SolidBrush(hover || DroppedDown ? Theme.Hover : Theme.Raised)) g.FillPath(fill, shape);
        using (var border = new Pen(DroppedDown || Focused ? Theme.Accent : hover ? Theme.Muted : Theme.Line, 1.2f)) g.DrawPath(border, shape);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(10, 0, r.Width - 38, r.Height), Enabled ? Theme.Text : Theme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        // Chevron.
        float cx = r.Width - 17, cy = r.Height / 2f;
        using var pen = new Pen(Theme.Muted, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new[] { new PointF(cx - 4, cy - 2), new PointF(cx, cy + 2), new PointF(cx + 4, cy - 2) });
    }
}

// One wallpaper card (library or gallery), drawn by hand: rounded corners, cover-cropped thumbnail,
// hover, a highlighted border when selected, an optional pill ("AKTİF", "YÜKLÜ") and a status line.
sealed class WallpaperCard : Control
{
    public const int W = 232, ThumbH = 130, H = ThumbH + 46;
    readonly string title;
    Image? thumb;
    bool selected, hover;
    string? pill, status;

    public WallpaperCard(string title, Image? thumb)
    {
        this.title = title;
        this.thumb = thumb;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(W, H);
        Margin = new Padding(8);
        Cursor = Cursors.Hand;
        Font = new Font(Theme.FontName, 9.75f, FontStyle.Bold);
        AccessibleName = title;
        AccessibleRole = AccessibleRole.PushButton;
    }

    public Image? Thumb { set { thumb?.Dispose(); thumb = value; Invalidate(); } }
    public bool Selected { get => selected; set { if (selected != value) { selected = value; Invalidate(); } } }
    public string? Pill { get => pill; set { if (pill != value) { pill = value; Invalidate(); } } }
    public string? Status { get => status; set { if (status != value) { status = value; Invalidate(); } } }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        var card = new RectangleF(1, 1, Width - 3, Height - 3);
        using var shape = Theme.Round(card, 12);
        using (var fill = new SolidBrush(hover ? Theme.Raised : Theme.Surface)) g.FillPath(fill, shape);

        // Thumbnail, clipped to the card's rounded top.
        var thumbRect = new RectangleF(card.X, card.Y, card.Width, ThumbH);
        g.SetClip(shape);
        if (thumb != null) g.DrawImage(thumb, thumbRect);
        else
        {
            using var grad = new LinearGradientBrush(thumbRect, Theme.Accent, Theme.Accent2, 35f);
            g.FillRectangle(grad, thumbRect);
            using var big = new Font(Theme.FontName, 34f, FontStyle.Bold);
            TextRenderer.DrawText(g, title.Length > 0 ? title[..1].ToUpperInvariant() : "?", big, Rectangle.Round(thumbRect), Color.FromArgb(235, 255, 255, 255),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (hover && !selected)
            using (var veil = new SolidBrush(Color.FromArgb(28, 255, 255, 255))) g.FillRectangle(veil, thumbRect);
        g.ResetClip();

        // Title, and a muted status on the right ("4,7 MB · MIT", "İndiriliyor %40").
        int statusWidth = 0;
        if (status != null)
        {
            using var small = new Font(Theme.FontName, 8.25f);
            statusWidth = Math.Min(110, TextRenderer.MeasureText(status, small).Width);
            TextRenderer.DrawText(g, status, small, new Rectangle(Width - 12 - statusWidth, ThumbH + 2, statusWidth, H - ThumbH - 6), Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
        var titleRect = new Rectangle(14, ThumbH + 2, Width - 28 - (statusWidth > 0 ? statusWidth + 6 : 0), H - ThumbH - 6);
        TextRenderer.DrawText(g, title, Font, titleRect, selected ? Color.White : Theme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);

        if (selected)
            using (var pen = new Pen(Theme.Accent, 2.5f)) g.DrawPath(pen, shape);
        if (pill != null)
        {
            using var pillFont = new Font(Theme.FontName, 7.5f, FontStyle.Bold);
            var size = TextRenderer.MeasureText(pill, pillFont);
            var r = new RectangleF(10, 10, size.Width + 12, size.Height + 4);
            using var pillPath = Theme.Round(r, r.Height / 2);
            using (var pb = new SolidBrush(selected ? Theme.Accent : Color.FromArgb(200, 20, 20, 26))) g.FillPath(pb, pillPath);
            TextRenderer.DrawText(g, pill, pillFont, Rectangle.Round(r), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { thumb?.Dispose(); Font.Dispose(); }
        base.Dispose(disposing);
    }

    public static Image? LoadThumb(string? path)
    {
        if (path == null) return null;
        try { return FitCover(File.ReadAllBytes(path)); }
        catch (IOException) { return null; }
    }

    // Static, cover-cropped copy at card size: no file lock, no animated GIF ticking, little memory.
    public static Image? FitCover(byte[] bytes)
    {
        try
        {
            using var img = Image.FromStream(new MemoryStream(bytes));
            float scale = Math.Max((float)W / img.Width, (float)ThumbH / img.Height);
            float sw = W / scale, sh = ThumbH / scale;
            var src = new RectangleF((img.Width - sw) / 2, (img.Height - sh) / 2, sw, sh);
            var bmp = new Bitmap(W, ThumbH);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, new RectangleF(0, 0, W, ThumbH), src, GraphicsUnit.Pixel);
            return bmp;
        }
        catch (Exception e) when (e is ArgumentException or OutOfMemoryException) { return null; } // not an image
    }
}

// The app window. Closing it frees it; the wallpaper keeps running from the tray.
sealed class MainForm : Form
{
    readonly WallpaperApp app;
    readonly FlowLayoutPanel libraryGrid = Grid(), galleryGrid = Grid();
    readonly Panel propsHost = new() { Dock = DockStyle.Fill };
    readonly Label count = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 12, 20, 0) };
    readonly Label meter = new() { AutoSize = true, ForeColor = Theme.Muted };
    readonly Label libraryTab, galleryTab, settingsTab;
    readonly FlowLayoutPanel settingsPage = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(28, 8, 16, 16), BackColor = Theme.Bg };
    readonly Control addButtons;
    readonly Label currentTitle = new() { Dock = DockStyle.Top, Height = 36, AutoEllipsis = true };
    readonly DarkCombo target = new() { Width = 210 }, fps = new() { Width = 160 }, language = new() { Width = 160 };
    readonly CheckBox muted = Check(L.T("Sesi kapat", "Mute sound")), audio = Check(L.T("Müziğe tepki ver", "React to music")),
        paused = Check(L.T("Duraklat", "Pause")), autostart = Check(L.T("Windows ile başlat", "Start with Windows")),
        gameMode = Check(L.T("Oyun/tam ekran açıkken tüm ekranlarda duraklat", "Pause all screens during games/fullscreen")),
        battery = Check(L.T("Pille çalışırken duraklat", "Pause on battery power"));
    readonly Button updateButton;
    List<(string Device, string Label)> monitors = [];
    List<LibraryItem> libraryItems = [];
    string[] shownPaths = [];
    bool loading, galleryLoaded;

    // null = all monitors; otherwise the device name the next pick applies to.
    string? Target => target.SelectedIndex > 0 && target.SelectedIndex <= monitors.Count ? monitors[target.SelectedIndex - 1].Device : null;
    string? CurrentSource => app.SourceFor(Target);

    public MainForm(WallpaperApp app)
    {
        this.app = app;
        Text = "Livli";
        Icon = app.AppIcon;
        Size = new Size(1280, 800);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font(Theme.FontName, 9.75f);
        currentTitle.Font = new Font(Theme.FontName, 14f, FontStyle.Bold);
        AllowDrop = true;

        // Header: tabs, count, add buttons, Livli's own load.
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 66, Padding = new Padding(24, 16, 16, 0), BackColor = Theme.Bg, WrapContents = false };
        libraryTab = Tab(L.T("Kütüphane", "Library"), () => ShowTab(Page.Library));
        galleryTab = Tab(L.T("Keşfet", "Discover"), () => ShowTab(Page.Gallery));
        settingsTab = Tab(L.T("Ayarlar", "Settings"), () => ShowTab(Page.Settings));
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        buttons.Controls.Add(Btn(L.T("+  Klasör ekle", "+  Add folder"), AddFolder));
        buttons.Controls.Add(Btn(L.T("+  Dosya ekle", "+  Add file"), AddFile));
        addButtons = buttons;
        header.Controls.AddRange([libraryTab, galleryTab, settingsTab, count, buttons]);

        // Right side: target monitor, what's on it, the wallpaper's own settings, Livli's load, update/quit.
        var side = new Panel { Dock = DockStyle.Right, Width = 380, BackColor = Theme.Surface, Padding = new Padding(22, 18, 12, 16) };
        // App-wide settings live on their own page so the wallpaper's settings get the whole side panel.
        var general = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(0, 4, 0, 12) };
        general.Controls.Add(Caption(L.T("GENEL", "GENERAL")));
        fps.Items.AddRange(["15", "30", L.T("60 (sınırsız)", "60 (unlimited)")]);
        language.Items.AddRange(["Türkçe", "English"]);
        general.Controls.Add(Row(L.T("FPS sınırı", "FPS limit"), fps));
        general.Controls.Add(Row(L.T("Dil", "Language"), language));
        general.Controls.AddRange([muted, audio, paused, autostart]);
        var optimization = Caption(L.T("OPTİMİZASYON", "OPTIMIZATION"));
        optimization.Margin = new Padding(0, 14, 0, 6);
        general.Controls.AddRange([optimization, gameMode, battery]);
        general.Controls.Add(new Label
        {
            Text = L.T("Ekranı kaplayan pencere olan monitördeki duvar kağıdı her zaman durur.",
                "The wallpaper behind a maximized or fullscreen window always pauses."),
            ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(330, 0), Margin = new Padding(0, 2, 0, 0),
        });

        settingsPage.Controls.Add(general);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 12, 0, 0) };
        meter.Margin = new Padding(0, 0, 0, 10);
        meter.Text = L.T("Livli kaynak kullanımı ölçülüyor...", "Measuring Livli's resource use...");
        bottom.Controls.Add(meter);
        bottom.SetFlowBreak(meter, true);
        updateButton = Btn("", () => _ = UpdateClickedAsync());
        bottom.Controls.Add(updateButton);
        bottom.Controls.Add(Btn(L.T("Livli'den çık", "Quit Livli"), app.Quit));
        bottom.Controls.Add(new Label
        {
            Text = $"{Updater.CurrentText}  ·  " + L.T("Pencereyi kapatınca duvar kağıdı arka planda çalışmaya devam eder. Dosyaları pencereye sürükleyip bırakabilirsin.",
                "Closing this window keeps the wallpaper running in the background. You can drop files onto this window."),
            ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(340, 0), Margin = new Padding(0, 10, 0, 0),
        });

        var targetRow = Row(L.T("Ekran", "Screen"), target);
        targetRow.Dock = DockStyle.Top;
        side.Controls.Add(propsHost);
        side.Controls.Add(Caption(L.T("DUVAR KAĞIDI AYARLARI", "WALLPAPER SETTINGS"), DockStyle.Top));
        side.Controls.Add(Separator());
        side.Controls.Add(currentTitle);
        side.Controls.Add(targetRow);
        side.Controls.Add(Caption(L.T("ŞU AN", "NOW SHOWING"), DockStyle.Top));
        side.Controls.Add(Separator(DockStyle.Bottom));
        side.Controls.Add(bottom);

        galleryGrid.Visible = settingsPage.Visible = false;
        Controls.Add(settingsPage);
        Controls.Add(galleryGrid);
        Controls.Add(libraryGrid);
        Controls.Add(header);
        Controls.Add(side);

        target.SelectedIndexChanged += (_, _) => { if (!loading) { RefreshSelection(); RefreshProps(); } };
        fps.SelectedIndexChanged += (_, _) => { if (!loading) _ = app.SetFpsAsync(new[] { 15, 30, 60 }[fps.SelectedIndex]); };
        muted.CheckedChanged += (_, _) => { if (!loading) app.SetMuted(muted.Checked); };
        audio.CheckedChanged += (_, _) => { if (!loading) app.SetAudio(audio.Checked); };
        paused.CheckedChanged += (_, _) => { if (!loading) app.SetUserPaused(paused.Checked); };
        autostart.CheckedChanged += (_, _) => { if (!loading) Autostart.Set(autostart.Checked); };
        gameMode.CheckedChanged += (_, _) => { if (!loading) app.SetOptimization(gameMode.Checked, battery.Checked); };
        battery.CheckedChanged += (_, _) => { if (!loading) app.SetOptimization(gameMode.Checked, battery.Checked); };
        language.SelectedIndexChanged += (_, _) => { if (!loading) app.SetLanguage(language.SelectedIndex == 1 ? "en" : "tr"); };
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) AddPaths(files); };

        RefreshUpdate();
        RefreshAll();
        ShowTab(Page.Library);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(Handle);
    }

    // Re-read everything from the app (called after the wallpaper or settings change elsewhere, e.g. the tray).
    public void RefreshAll()
    {
        loading = true;
        var s = app.Settings;
        var oldTarget = Target;
        monitors = WallpaperApp.Monitors();
        target.Items.Clear();
        target.Items.Add(L.T("Tüm ekranlar", "All screens"));
        foreach (var m in monitors) target.Items.Add(m.Label);
        target.SelectedIndex = Math.Max(0, monitors.FindIndex(m => m.Device == oldTarget) + 1);
        fps.SelectedIndex = s.Fps switch { 15 => 0, 30 => 1, _ => 2 };
        muted.Checked = s.Muted;
        audio.Checked = s.Audio;
        paused.Checked = app.UserPaused;
        autostart.Checked = Autostart.IsOn;
        language.SelectedIndex = L.English ? 1 : 0;
        gameMode.Checked = s.GameMode;
        battery.Checked = s.PauseOnBattery;
        loading = false;
        RefreshLibrary();
        RefreshProps();
    }

    public void ShowStats(SystemMonitor.Stats s) =>
        meter.Text = L.T("Livli şu an", "Livli now") + $"  ·  CPU %{s.LivliCpu:0.0}  ·  GPU %{s.LivliGpu:0}  ·  RAM {s.LivliRamMb:0} MB";

    enum Page { Library, Gallery, Settings }

    void ShowTab(Page page)
    {
        libraryGrid.Visible = page == Page.Library;
        galleryGrid.Visible = page == Page.Gallery;
        settingsPage.Visible = page == Page.Settings;
        addButtons.Visible = count.Visible = page == Page.Library;
        libraryTab.ForeColor = page == Page.Library ? Theme.Text : Theme.Muted;
        galleryTab.ForeColor = page == Page.Gallery ? Theme.Text : Theme.Muted;
        settingsTab.ForeColor = page == Page.Settings ? Theme.Text : Theme.Muted;
        if (page == Page.Gallery && !galleryLoaded) _ = LoadGalleryAsync();
    }

    public void RefreshUpdate()
    {
        bool available = app.AvailableUpdate != null;
        updateButton.Text = app.AvailableUpdate is { } u ? L.T($"Güncelle ({u.Tag})", $"Update ({u.Tag})") : L.T("Güncellemeleri denetle", "Check for updates");
        updateButton.Tag = available ? "primary" : null;
        Theme.Apply(updateButton.Parent ?? updateButton);
    }

    // First click checks GitHub; when a newer version exists the same button installs it.
    async Task UpdateClickedAsync()
    {
        updateButton.Enabled = false;
        try
        {
            if (app.AvailableUpdate is not { } update)
            {
                updateButton.Text = L.T("Denetleniyor...", "Checking...");
                app.AvailableUpdate = await Updater.CheckAsync();
                if (app.AvailableUpdate == null)
                    MessageBox.Show(this, L.T($"Livli güncel ({Updater.CurrentText}).", $"Livli is up to date ({Updater.CurrentText})."), "Livli", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                updateButton.Text = L.T("İndiriliyor...", "Downloading...");
                await Updater.InstallAsync(update, new Progress<int>(p => updateButton.Text = L.T($"İndiriliyor %{p}", $"Downloading {p}%")));
                app.Quit(); // the new version is starting
                return;
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or IOException
                                      or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            MessageBox.Show(this, L.T("Güncelleme yapılamadı: ", "Update failed: ") + e.Message, "Livli", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        updateButton.Enabled = true;
        RefreshUpdate();
    }

    void RefreshLibrary()
    {
        libraryItems = Library.Load(app.Settings.Library ?? []);
        var paths = libraryItems.Select(i => i.Path).ToArray();
        if (!paths.SequenceEqual(shownPaths))
        {
            shownPaths = paths;
            libraryGrid.SuspendLayout();
            DisposeChildren(libraryGrid);
            foreach (var item in libraryItems) libraryGrid.Controls.Add(LibraryCard(item));
            if (libraryItems.Count == 0)
                libraryGrid.Controls.Add(new Label { Text = L.T("Henüz duvar kağıdı yok. Keşfet'ten indir ya da bir klasör, video veya resim ekle.", "No wallpapers yet. Download from Discover or add a folder, video or picture."), ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(8) });
            libraryGrid.ResumeLayout();
        }
        count.Text = L.T($"{libraryItems.Count} duvar kağıdı", $"{libraryItems.Count} wallpapers");
        RefreshSelection();
        foreach (var card in galleryGrid.Controls.OfType<WallpaperCard>()) MarkInstalled(card);
    }

    // Highlights what the selected screen shows; "AKTİF" when it is on screen, "EKRAN 2" when only on another monitor.
    void RefreshSelection()
    {
        var current = CurrentSource;
        foreach (var card in libraryGrid.Controls.OfType<WallpaperCard>())
        {
            var item = (LibraryItem)card.Tag!;
            card.Selected = Library.SamePath(item.Path, current);
            var on = monitors.Select((m, i) => (m, i)).Where(x => Library.SamePath(item.Path, app.SourceFor(x.m.Device))).Select(x => x.i + 1).ToList();
            card.Pill = card.Selected ? L.T("AKTİF", "ACTIVE")
                : on.Count > 0 ? L.T("EKRAN ", "SCREEN ") + string.Join(", ", on) : null;
        }
        var title = libraryItems.FirstOrDefault(i => Library.SamePath(i.Path, current))?.Title;
        currentTitle.Text = title ?? current switch
        {
            null => L.T("Duvar kağıdı seçilmedi", "No wallpaper selected"),
            { } src when !Directory.Exists(src) && !File.Exists(src) && !src.StartsWith("http") => L.T("Seçili duvar kağıdı bulunamadı", "Selected wallpaper not found"),
            { } src => Path.GetFileName(src),
        };
    }

    void RefreshProps()
    {
        DisposeChildren(propsHost);
        var source = CurrentSource;
        Control content = app.PropsFor(source) is { } props && source != null
            ? new PropsPanel(props, js => app.SendToPages(source, js), () => { app.ResetProps(source); RefreshProps(); }) { Dock = DockStyle.Fill }
            : new Label { Text = L.T("Bu duvar kağıdının ayarı yok.", "This wallpaper has no settings."), ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 30 };
        propsHost.Controls.Add(content);
        Theme.Apply(propsHost);
    }

    WallpaperCard LibraryCard(LibraryItem item)
    {
        var card = new WallpaperCard(item.Title, WallpaperCard.LoadThumb(item.Thumbnail)) { Tag = item };
        // MouseDown, not Click: the click that activates an inactive window can lose its button-up.
        card.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) app.SetSource(item.Path, Target); };
        var menu = new ContextMenuStrip { Renderer = Theme.MenuRenderer, ForeColor = Theme.Text, ShowImageMargin = false };
        menu.Items.Add(L.T("Klasörünü aç", "Open folder"), null, (_, _) =>
            System.Diagnostics.Process.Start("explorer.exe", Directory.Exists(item.Path) ? $"\"{item.Path}\"" : $"/select,\"{item.Path}\""));
        if (item.UserAdded) menu.Items.Add(L.T("Listeden kaldır", "Remove from list"), null, (_, _) => app.RemoveFromLibrary(item.Path));
        card.ContextMenuStrip = menu;
        return card;
    }

    async Task LoadGalleryAsync()
    {
        galleryLoaded = true;
        var status = new Label { Text = L.T("Galeri yükleniyor...", "Loading gallery..."), ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(8) };
        galleryGrid.Controls.Add(status);
        List<GalleryItem> items;
        try { items = await Gallery.LoadAsync(); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            status.Text = L.T("Galeri yüklenemedi (internet bağlantısını kontrol et). Tekrar denemek için sekmeye yeniden tıkla.",
                "Could not load the gallery (check your connection). Click the tab again to retry.");
            galleryLoaded = false;
            return;
        }
        if (IsDisposed) return;
        galleryGrid.SuspendLayout();
        DisposeChildren(galleryGrid);
        var cards = items.Select(GalleryCard).ToList();
        galleryGrid.Controls.AddRange([.. cards]);
        galleryGrid.ResumeLayout();
        // Previews arrive in parallel; each card fills in when its image lands.
        foreach (var (card, item) in cards.Zip(items))
            _ = Task.Run(() => Gallery.PreviewAsync(item.Preview)).ContinueWith(t =>
            {
                if (!card.IsDisposed && t.Result is { } img) card.Thumb = img; else t.Result?.Dispose();
            }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    WallpaperCard GalleryCard(GalleryItem item)
    {
        var card = new WallpaperCard(item.Title, null) { Tag = item };
        MarkInstalled(card);
        card.MouseDown += async (_, e) =>
        {
            if (e.Button != MouseButtons.Left || card.Status?.EndsWith('%') == true) return; // already downloading
            if (Installed(item) is { } existing) { app.SetSource(existing.Path, Target); return; }
            // Progress reports are posted to the UI queue and can land after the install finished: ignore late ones.
            bool finished = false;
            try
            {
                var dir = await Gallery.InstallAsync(item, new Progress<int>(p => { if (!finished) card.Status = L.T($"İndiriliyor %{p}", $"Downloading {p}%"); }));
                finished = true;
                if (IsDisposed) return;
                app.SetSource(dir, Target); // refreshes the library, which marks this card installed
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException
                                           or UnauthorizedAccessException or NotSupportedException) // a corrupt zip is InvalidDataException
            {
                finished = true;
                if (IsDisposed) return;
                MarkInstalled(card);
                MessageBox.Show(this, L.T($"\"{item.Title}\" indirilemedi: ", $"Could not download \"{item.Title}\": ") + ex.Message, "Livli", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        var menu = new ContextMenuStrip { Renderer = Theme.MenuRenderer, ForeColor = Theme.Text, ShowImageMargin = false };
        menu.Items.Add(L.T("GitHub sayfasını aç", "Open GitHub page"), null, (_, _) =>
        {
            if (Uri.TryCreate(item.Source, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
        });
        card.ContextMenuStrip = menu;
        var tip = new ToolTip();
        tip.SetToolTip(card, $"{(L.English ? item.DescriptionEn ?? item.Description : item.Description)}\n{item.Author} · {item.License}");
        card.Disposed += (_, _) => tip.Dispose();
        return card;
    }

    // Installed from the gallery (origin marker), or already in the library under the same title (added by hand).
    LibraryItem? Installed(GalleryItem item) =>
        libraryItems.FirstOrDefault(i => i.Origin == item.Download)
        ?? libraryItems.FirstOrDefault(i => string.Equals(i.Title, item.Title, StringComparison.OrdinalIgnoreCase));

    void MarkInstalled(WallpaperCard card)
    {
        if (card.Tag is not GalleryItem item) return;
        bool installed = Installed(item) != null;
        card.Pill = installed ? L.T("YÜKLÜ", "INSTALLED") : null;
        card.Status = installed ? null : $"{item.SizeMb:0.#} MB · {(item.License == "Diğer" ? L.T("Diğer", "Other") : item.License)}";
    }

    void AddFolder()
    {
        using var d = new FolderBrowserDialog { Description = L.T("Duvar kağıdı klasörünü seç (içinde index.html ya da LivelyInfo.json olan)", "Pick a wallpaper folder (one with index.html or LivelyInfo.json)") };
        if (d.ShowDialog(this) == DialogResult.OK) AddPaths([d.SelectedPath]);
    }

    void AddFile()
    {
        var media = string.Join(";", MediaWallpaper.Extensions.Select(e => "*" + e));
        using var d = new OpenFileDialog
        {
            Multiselect = true,
            Filter = L.T("Duvar kağıdı", "Wallpaper") + $"|*.html;*.htm;{media}|" + L.T("Video ve resim", "Video and pictures") + $"|{media}|" + L.T("Web sayfası", "Web page") + "|*.html;*.htm",
        };
        if (d.ShowDialog(this) == DialogResult.OK) AddPaths(d.FileNames);
    }

    void AddPaths(string[] paths)
    {
        var rejected = app.AddFiles(paths, Target);
        if (rejected.Count > 0)
            MessageBox.Show(this, L.T("Bunlar eklenemedi (desteklenen: klasör, .html, video .mp4/.webm, resim, .gif):\n", "These could not be added (supported: folder, .html, video .mp4/.webm, pictures, .gif):\n")
                + string.Join("\n", rejected), "Livli", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Theme.Apply(this);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        DisposeChildren(libraryGrid); // thumbnails are bitmaps: free them with the window
        DisposeChildren(galleryGrid);
        base.OnFormClosed(e);
    }

    static FlowLayoutPanel Grid() => new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16, 4, 16, 16), BackColor = Theme.Bg };

    static void DisposeChildren(Control parent)
    {
        foreach (var c in parent.Controls.Cast<Control>().ToList()) c.Dispose();
    }

    Label Tab(string text, Action click)
    {
        var l = new Label { Text = text, Font = new Font(Theme.FontName, 17f, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 0, 18, 0), Cursor = Cursors.Hand };
        l.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) click(); }; // see LibraryCard: Click can be lost
        return l;
    }

    static Control Row(string label, Control input)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 6) };
        row.Controls.Add(new Label { Text = label, AutoSize = false, Width = 90, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 8, 0) });
        row.Controls.Add(input);
        return row;
    }

    static CheckBox Check(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 5, 0, 5) };

    static Label Caption(string text, DockStyle dock = DockStyle.None) =>
        new() { Text = text, ForeColor = Theme.Muted, Font = new Font(Theme.FontName, 8.25f, FontStyle.Bold), AutoSize = dock == DockStyle.None, Dock = dock, Height = 24, Margin = new Padding(0, 0, 0, 6) };

    static Control Separator(DockStyle dock = DockStyle.Top)
    {
        var wrap = new Panel { Dock = dock, Height = 17, Padding = new Padding(0, 8, 10, 8) };
        wrap.Controls.Add(new Panel { Dock = DockStyle.Fill, BackColor = Theme.Line });
        return wrap;
    }

    static Button Btn(string text, Action click)
    {
        var b = new Button { Text = text, AutoSize = true, Height = 34, Padding = new Padding(10, 3, 10, 3), Margin = new Padding(0, 0, 8, 0) };
        b.Click += (_, _) => click();
        return b;
    }
}
