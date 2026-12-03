using System.Drawing.Drawing2D;
using System.Text.Json;

namespace Livli;

record LibraryItem(string Path, string Title, string? Thumbnail, bool UserAdded);

// Wallpapers shown in the window: ones the user added + everything installed in Lively's library.
static class Library
{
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
        var folders = roots.Select(r => Path.Combine(r, "Library", "wallpapers")).Append(Path.Combine(local, "Livli", "Library")); // + Livli's own downloads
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
        return new(path, title, thumb, user);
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

// One wallpaper in the library grid, drawn by hand: rounded corners, cover-cropped thumbnail, hover and "active" states.
sealed class WallpaperCard : Control
{
    public const int W = 232, ThumbH = 130, H = ThumbH + 46;
    public readonly LibraryItem Item;
    readonly Image? thumb;
    bool selected, hover;

    public WallpaperCard(LibraryItem item, bool selected)
    {
        Item = item;
        this.selected = selected;
        thumb = LoadThumb(item.Thumbnail);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(W, H);
        Margin = new Padding(8);
        Cursor = Cursors.Hand;
        Font = new Font(Theme.FontName, 9.75f, FontStyle.Bold);
        AccessibleName = item.Title;
        AccessibleRole = AccessibleRole.PushButton;
    }

    public bool Selected
    {
        get => selected;
        set { if (selected != value) { selected = value; Invalidate(); } }
    }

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
            TextRenderer.DrawText(g, Item.Title[..1].ToUpperInvariant(), big, Rectangle.Round(thumbRect), Color.FromArgb(235, 255, 255, 255),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (hover && !selected)
            using (var veil = new SolidBrush(Color.FromArgb(28, 255, 255, 255))) g.FillRectangle(veil, thumbRect);
        g.ResetClip();

        var titleRect = new Rectangle(14, ThumbH + 2, Width - 28, H - ThumbH - 6);
        TextRenderer.DrawText(g, Item.Title, Font, titleRect, selected ? Color.White : Theme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);

        if (selected)
        {
            using var pen = new Pen(Theme.Accent, 2.5f);
            g.DrawPath(pen, shape);
            // "AKTİF" pill on the thumbnail.
            using var pillFont = new Font(Theme.FontName, 7.5f, FontStyle.Bold);
            var size = TextRenderer.MeasureText("AKTİF", pillFont);
            var pill = new RectangleF(10, 10, size.Width + 12, size.Height + 4);
            using var pillPath = Theme.Round(pill, pill.Height / 2);
            using (var pb = new SolidBrush(Theme.Accent)) g.FillPath(pb, pillPath);
            TextRenderer.DrawText(g, "AKTİF", pillFont, Rectangle.Round(pill), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { thumb?.Dispose(); Font.Dispose(); }
        base.Dispose(disposing);
    }

    // Static, cover-cropped copy at card size: no file lock, no animated GIF ticking, little memory.
    static Image? LoadThumb(string? path)
    {
        if (path == null) return null;
        try
        {
            using var img = Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
            float scale = Math.Max((float)W / img.Width, (float)ThumbH / img.Height);
            float sw = W / scale, sh = ThumbH / scale;
            var src = new RectangleF((img.Width - sw) / 2, (img.Height - sh) / 2, sw, sh);
            var bmp = new Bitmap(W, ThumbH);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, new RectangleF(0, 0, W, ThumbH), src, GraphicsUnit.Pixel);
            return bmp;
        }
        catch (Exception e) when (e is IOException or ArgumentException or OutOfMemoryException) { return null; } // missing or not an image
    }
}

// The app window. Closing it frees it; the wallpaper keeps running from the tray.
sealed class MainForm : Form
{
    readonly WallpaperApp app;
    readonly FlowLayoutPanel grid = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16, 4, 16, 16), BackColor = Theme.Bg };
    readonly Panel propsHost = new() { Dock = DockStyle.Fill };
    readonly Label count = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 12, 28, 0) };
    readonly Label currentTitle = new() { Dock = DockStyle.Top, Height = 36, AutoEllipsis = true };
    readonly ComboBox fps = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    readonly CheckBox muted = Check("Sesi kapat"), audio = Check("Müziğe tepki ver"), paused = Check("Duraklat"), autostart = Check("Windows ile başlat");
    readonly Button updateButton;
    string[] shownPaths = [];
    bool loading;

    public MainForm(WallpaperApp app)
    {
        this.app = app;
        Text = "Livli";
        Icon = app.AppIcon;
        Size = new Size(1240, 760);
        MinimumSize = new Size(860, 560);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font(Theme.FontName, 9.75f);
        currentTitle.Font = new Font(Theme.FontName, 14f, FontStyle.Bold);

        // Header: title, count, add buttons.
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 66, Padding = new Padding(24, 16, 16, 0), BackColor = Theme.Bg, WrapContents = false };
        header.Controls.Add(new Label { Text = "Kütüphane", Font = new Font(Theme.FontName, 17f, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 0, 10, 0) });
        header.Controls.Add(count);
        header.Controls.Add(Btn("+  Klasör ekle", AddFolder));
        header.Controls.Add(Btn("+  HTML dosyası ekle", AddFile));

        // Right side: what's active, general settings, the wallpaper's own settings, update/quit.
        var side = new Panel { Dock = DockStyle.Right, Width = 380, BackColor = Theme.Surface, Padding = new Padding(22, 18, 12, 16) };
        var general = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(0, 4, 0, 12) };
        general.Controls.Add(Caption("GENEL"));
        var fpsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 6) };
        fpsRow.Controls.Add(new Label { Text = "FPS sınırı", AutoSize = true, Margin = new Padding(0, 7, 14, 0) });
        fps.Items.AddRange(["15", "30", "60 (sınırsız)"]);
        fpsRow.Controls.Add(fps);
        general.Controls.Add(fpsRow);
        general.Controls.AddRange([muted, audio, paused, autostart]);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 12, 0, 0) };
        updateButton = Btn("", () => _ = UpdateClickedAsync());
        bottom.Controls.Add(updateButton);
        bottom.Controls.Add(Btn("Livli'den çık", app.Quit));
        bottom.Controls.Add(new Label
        {
            Text = $"{Updater.CurrentText}  ·  Pencereyi kapatınca duvar kağıdı arka planda çalışmaya devam eder.",
            ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(340, 0), Margin = new Padding(0, 10, 0, 0),
        });

        side.Controls.Add(propsHost);
        side.Controls.Add(Caption("DUVAR KAĞIDI AYARLARI", DockStyle.Top));
        side.Controls.Add(Separator());
        side.Controls.Add(general);
        side.Controls.Add(Separator());
        side.Controls.Add(currentTitle);
        side.Controls.Add(Caption("ŞU AN", DockStyle.Top));
        side.Controls.Add(Separator(DockStyle.Bottom));
        side.Controls.Add(bottom);

        Controls.Add(grid);
        Controls.Add(header);
        Controls.Add(side);

        fps.SelectedIndexChanged += (_, _) => { if (!loading) _ = app.SetFpsAsync(new[] { 15, 30, 60 }[fps.SelectedIndex]); };
        muted.CheckedChanged += (_, _) => { if (!loading) app.SetMuted(muted.Checked); };
        audio.CheckedChanged += (_, _) => { if (!loading) app.SetAudio(audio.Checked); };
        paused.CheckedChanged += (_, _) => { if (!loading) app.SetUserPaused(paused.Checked); };
        autostart.CheckedChanged += (_, _) => { if (!loading) Autostart.Set(autostart.Checked); };

        RefreshUpdate();
        RefreshAll();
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
        fps.SelectedIndex = s.Fps switch { 15 => 0, 30 => 1, _ => 2 };
        muted.Checked = s.Muted;
        audio.Checked = s.Audio;
        paused.Checked = app.UserPaused;
        autostart.Checked = Autostart.IsOn;
        loading = false;
        RefreshLibrary();
        RefreshProps();
    }

    public void RefreshUpdate()
    {
        bool available = app.AvailableUpdate != null;
        updateButton.Text = app.AvailableUpdate is { } u ? $"Güncelle ({u.Tag})" : "Güncellemeleri denetle";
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
                updateButton.Text = "Denetleniyor...";
                app.AvailableUpdate = await Updater.CheckAsync();
                if (app.AvailableUpdate == null)
                    MessageBox.Show(this, $"Livli güncel ({Updater.CurrentText}).", "Livli", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                updateButton.Text = "İndiriliyor...";
                await Updater.InstallAsync(update, new Progress<int>(p => updateButton.Text = $"İndiriliyor %{p}"));
                app.Quit(); // the new version is starting
                return;
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or IOException
                                      or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            MessageBox.Show(this, "Güncelleme yapılamadı: " + e.Message, "Livli", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        updateButton.Enabled = true;
        RefreshUpdate();
    }

    void RefreshLibrary()
    {
        var items = Library.Load(app.Settings.Library ?? []);
        var paths = items.Select(i => i.Path).ToArray();
        if (paths.SequenceEqual(shownPaths))
        {
            // Same library, only the active wallpaper changed: no need to reload thumbnails.
            foreach (var card in grid.Controls.OfType<WallpaperCard>()) card.Selected = SamePath(card.Item.Path, app.Settings.Source);
        }
        else
        {
            shownPaths = paths;
            grid.SuspendLayout();
            DisposeChildren(grid);
            foreach (var item in items) grid.Controls.Add(Card(item));
            if (items.Count == 0)
                grid.Controls.Add(new Label { Text = "Henüz duvar kağıdı yok. Yukarıdan bir klasör ya da HTML dosyası ekle.", ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(8) });
            grid.ResumeLayout();
        }
        count.Text = $"{items.Count} duvar kağıdı";

        var current = items.FirstOrDefault(i => SamePath(i.Path, app.Settings.Source));
        currentTitle.Text = current?.Title ?? app.Settings.Source switch
        {
            null => "Duvar kağıdı seçilmedi",
            { } src when !Directory.Exists(src) && !File.Exists(src) && !src.StartsWith("http") => "Seçili duvar kağıdı bulunamadı",
            { } src => Path.GetFileName(src),
        };
    }

    void RefreshProps()
    {
        DisposeChildren(propsHost);
        Control content = app.Props is { } props
            ? new PropsPanel(props, app.SendToPages, () => { app.ResetProps(); RefreshProps(); }) { Dock = DockStyle.Fill }
            : new Label { Text = "Bu duvar kağıdının ayarı yok.", ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 30 };
        propsHost.Controls.Add(content);
        Theme.Apply(propsHost);
    }

    WallpaperCard Card(LibraryItem item)
    {
        var card = new WallpaperCard(item, SamePath(item.Path, app.Settings.Source));
        card.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) app.SetSource(item.Path); };
        var menu = new ContextMenuStrip { Renderer = Theme.MenuRenderer, ForeColor = Theme.Text, ShowImageMargin = false };
        menu.Items.Add("Klasörünü aç", null, (_, _) =>
            System.Diagnostics.Process.Start("explorer.exe", Directory.Exists(item.Path) ? $"\"{item.Path}\"" : $"/select,\"{item.Path}\""));
        if (item.UserAdded) menu.Items.Add("Listeden kaldır", null, (_, _) => app.RemoveFromLibrary(item.Path));
        card.ContextMenuStrip = menu;
        return card;
    }

    void AddFolder()
    {
        using var d = new FolderBrowserDialog { Description = "Duvar kağıdı klasörünü seç (içinde index.html ya da LivelyInfo.json olan)" };
        if (d.ShowDialog(this) == DialogResult.OK) app.AddToLibrary(d.SelectedPath);
    }

    void AddFile()
    {
        using var d = new OpenFileDialog { Filter = "Web sayfası|*.html;*.htm" };
        if (d.ShowDialog(this) == DialogResult.OK) app.AddToLibrary(d.FileName);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Theme.Apply(this);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        DisposeChildren(grid); // thumbnails are bitmaps: free them with the window
        base.OnFormClosed(e);
    }

    static bool SamePath(string a, string? b) => b != null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    static void DisposeChildren(Control parent)
    {
        foreach (var c in parent.Controls.Cast<Control>().ToList()) c.Dispose();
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
