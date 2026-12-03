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

// The app window. Closing it frees it; the wallpaper keeps running from the tray.
sealed class MainForm : Form
{
    static readonly Color Bg = Color.FromArgb(22, 22, 27), Surface = Color.FromArgb(32, 32, 39),
        Raised = Color.FromArgb(46, 46, 56), Accent = Color.FromArgb(108, 132, 255), Muted = Color.FromArgb(150, 150, 165);
    const int CardW = 210, ThumbH = 118;

    readonly WallpaperApp app;
    readonly FlowLayoutPanel grid = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(14, 4, 14, 14), BackColor = Bg };
    readonly Panel propsHost = new() { Dock = DockStyle.Fill };
    readonly Label currentTitle = new() { Dock = DockStyle.Top, Height = 34, Font = new Font("Segoe UI Semibold", 13f), AutoEllipsis = true };
    readonly ComboBox fps = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    readonly CheckBox muted = Check("Sesi kapat"), audio = Check("Müziğe tepki ver"), paused = Check("Duraklat"), autostart = Check("Windows ile başlat");
    readonly Button updateButton;
    bool loading;

    public MainForm(WallpaperApp app)
    {
        this.app = app;
        Text = "Livli";
        Icon = app.AppIcon;
        Size = new Size(1180, 720);
        MinimumSize = new Size(820, 520);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        ForeColor = Color.FromArgb(230, 230, 236);
        Font = new Font("Segoe UI", 9.5f);

        // Header: title + add buttons.
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(20, 14, 14, 0), BackColor = Bg, WrapContents = false };
        header.Controls.Add(new Label { Text = "Kütüphane", Font = new Font("Segoe UI Semibold", 15f), AutoSize = true, Margin = new Padding(0, 0, 24, 0) });
        header.Controls.Add(Btn("+ Klasör ekle", AddFolder));
        header.Controls.Add(Btn("+ HTML dosyası ekle", AddFile));

        // Right side: general settings on top, the wallpaper's own settings below.
        var side = new Panel { Dock = DockStyle.Right, Width = 360, BackColor = Surface, Padding = new Padding(18, 14, 10, 14) };
        var general = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(0, 6, 0, 10) };
        general.Controls.Add(Caption("GENEL"));
        var fpsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 6) };
        fpsRow.Controls.Add(new Label { Text = "FPS sınırı", AutoSize = true, Margin = new Padding(0, 6, 12, 0) });
        fps.Items.AddRange(["15", "30", "60 (sınırsız)"]);
        fpsRow.Controls.Add(fps);
        general.Controls.Add(fpsRow);
        general.Controls.AddRange([muted, audio, paused, autostart]);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 8, 0, 0) };
        updateButton = Btn("", () => _ = UpdateClickedAsync());
        bottom.Controls.Add(updateButton);
        bottom.Controls.Add(Btn("Livli'den çık", app.Quit));
        bottom.Controls.Add(new Label
        {
            Text = $"{Updater.CurrentText}  ·  Pencereyi kapatınca duvar kağıdı arka planda çalışmaya devam eder.",
            ForeColor = Muted, AutoSize = true, MaximumSize = new Size(320, 0), Margin = new Padding(0, 8, 0, 0),
        });
        RefreshUpdate();
        side.Controls.Add(propsHost);
        side.Controls.Add(Caption("DUVAR KAĞIDI AYARLARI", DockStyle.Top));
        side.Controls.Add(general);
        side.Controls.Add(currentTitle);
        side.Controls.Add(bottom);

        Controls.Add(grid);
        Controls.Add(header);
        Controls.Add(side);

        fps.SelectedIndexChanged += (_, _) => { if (!loading) _ = app.SetFpsAsync(new[] { 15, 30, 60 }[fps.SelectedIndex]); };
        muted.CheckedChanged += (_, _) => { if (!loading) app.SetMuted(muted.Checked); };
        audio.CheckedChanged += (_, _) => { if (!loading) app.SetAudio(audio.Checked); };
        paused.CheckedChanged += (_, _) => { if (!loading) app.SetUserPaused(paused.Checked); };
        autostart.CheckedChanged += (_, _) => { if (!loading) Autostart.Set(autostart.Checked); };

        RefreshAll();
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

    public void RefreshUpdate() =>
        updateButton.Text = app.AvailableUpdate is { } u ? $"Güncelle ({u.Tag})" : "Güncellemeleri denetle";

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
        grid.SuspendLayout();
        DisposeChildren(grid);
        var items = Library.Load(app.Settings.Library ?? []);
        foreach (var item in items) grid.Controls.Add(Card(item));
        if (items.Count == 0)
            grid.Controls.Add(new Label { Text = "Henüz duvar kağıdı yok. Yukarıdan bir klasör ya da HTML dosyası ekle.", ForeColor = Muted, AutoSize = true, Margin = new Padding(6) });
        grid.ResumeLayout();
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
            : new Label { Text = "Bu duvar kağıdının ayarı yok.", ForeColor = Muted, Dock = DockStyle.Top, Height = 30 };
        propsHost.Controls.Add(content);
        Theme(content);
    }

    Control Card(LibraryItem item)
    {
        bool selected = SamePath(item.Path, app.Settings.Source);
        var card = new Panel { Size = new Size(CardW, ThumbH + 40), Margin = new Padding(6), Padding = new Padding(2), BackColor = selected ? Accent : Surface, Cursor = Cursors.Hand };
        var pic = new PictureBox { Dock = DockStyle.Top, Height = ThumbH, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black, Image = LoadThumb(item.Thumbnail) };
        var title = new Label { Dock = DockStyle.Fill, Text = item.Title, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 4, 0), AutoEllipsis = true, BackColor = selected ? Accent : Surface };
        card.Controls.Add(title);
        card.Controls.Add(pic);

        void Apply(object? s, EventArgs e) { if (e is MouseEventArgs { Button: MouseButtons.Left }) app.SetSource(item.Path); }
        foreach (var c in new Control[] { card, pic, title }) c.Click += Apply;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Klasörünü aç", null, (_, _) =>
            System.Diagnostics.Process.Start("explorer.exe", Directory.Exists(item.Path) ? $"\"{item.Path}\"" : $"/select,\"{item.Path}\""));
        if (item.UserAdded) menu.Items.Add("Listeden kaldır", null, (_, _) => app.RemoveFromLibrary(item.Path));
        card.ContextMenuStrip = pic.ContextMenuStrip = title.ContextMenuStrip = menu;
        return card;
    }

    // Small static copy of the thumbnail: no file lock, no animated GIF ticking in the background.
    static Image? LoadThumb(string? path)
    {
        if (path == null) return null;
        try
        {
            using var img = Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
            var h = Math.Max(1, CardW * img.Height / Math.Max(1, img.Width));
            var bmp = new Bitmap(CardW, h);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, 0, 0, CardW, h);
            return bmp;
        }
        catch (Exception e) when (e is IOException or ArgumentException or OutOfMemoryException) { return null; } // missing or not an image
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
        Theme(this);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        DisposeChildren(grid); // thumbnails are bitmaps: free them with the window
        base.OnFormClosed(e);
    }

    static bool SamePath(string a, string? b) => b != null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    static void DisposeChildren(Control parent)
    {
        foreach (var c in parent.Controls.Cast<Control>().ToList())
        {
            foreach (var pic in c.Controls.OfType<PictureBox>()) pic.Image?.Dispose();
            c.Dispose();
        }
    }

    static CheckBox Check(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 4, 0, 4) };

    static Label Caption(string text, DockStyle dock = DockStyle.None) =>
        new() { Text = text, ForeColor = Muted, Font = new Font("Segoe UI Semibold", 8.5f), AutoSize = dock == DockStyle.None, Dock = dock, Height = 26, Margin = new Padding(0, 0, 0, 6) };

    static Button Btn(string text, Action click)
    {
        var b = new Button { Text = text, AutoSize = true, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(0, 0, 8, 0) };
        b.Click += (_, _) => click();
        return b;
    }

    // Dark look for the stock WinForms controls (they don't follow the parent's colors on their own).
    static void Theme(Control root)
    {
        foreach (Control c in root.Controls)
        {
            switch (c)
            {
                case Button b when b.Tag as string != "color":
                    b.FlatStyle = FlatStyle.Flat;
                    b.BackColor = Raised;
                    b.ForeColor = Color.White;
                    b.FlatAppearance.BorderColor = Raised;
                    b.FlatAppearance.MouseOverBackColor = Accent;
                    break;
                case ComboBox cb:
                    cb.FlatStyle = FlatStyle.Flat;
                    cb.BackColor = Raised;
                    cb.ForeColor = Color.White;
                    break;
                case TextBox t:
                    t.BorderStyle = BorderStyle.FixedSingle;
                    t.BackColor = Raised;
                    t.ForeColor = Color.White;
                    break;
            }
            Theme(c);
        }
    }
}
