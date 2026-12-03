using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Livli;

// Lively's customization format: LivelyProperties.json in the wallpaper folder holds the controls and default
// values; the page receives each value through livelyPropertyListener(name, value). Our edited copy lives in AppData.
sealed class LivelyProps
{
    public readonly string Folder;
    public readonly JsonObject Root;
    readonly string savePath;

    LivelyProps(string folder, JsonObject root, string savePath) => (Folder, Root, this.savePath) = (folder, root, savePath);

    public static LivelyProps? Load(string? source)
    {
        if (source == null || !Directory.Exists(source)) return null;
        var defaults = Path.Combine(source, "LivelyProperties.json");
        if (!File.Exists(defaults)) return null;
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(source).ToLowerInvariant())))[..16];
        var save = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Livli", "props", id + ".json");
        foreach (var file in new[] { save, defaults })
        {
            try
            {
                // Lively's own parser is lenient and some wallpapers ship trailing commas or /* comments */.
                var options = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
                if (File.Exists(file) && JsonNode.Parse(File.ReadAllText(file), documentOptions: options) is JsonObject root) return new(source, root, save);
            }
            catch (JsonException) { } // corrupt saved copy: fall back to the wallpaper's defaults
        }
        return null;
    }

    public void Set(string name, JsonNode value)
    {
        Root[name]!["value"] = value;
        Directory.CreateDirectory(Path.GetDirectoryName(savePath)!);
        File.WriteAllText(savePath, Root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Reset()
    {
        File.Delete(savePath);
    }

    // JS that pushes one value to the page (null for controls that carry no value).
    public string? Script(string name)
    {
        if (Root[name] is not JsonObject p || p["value"] is not { } value) return null;
        var type = (string?)p["type"];
        if (type is "label" or "button") return null;
        // Lively passes folderDropdown values as "<folder>\<file>".
        var arg = type == "folderDropdown" ? JsonSerializer.Serialize((string?)p["folder"] + "\\" + (string?)value) : value.ToJsonString();
        return $"window.livelyPropertyListener && livelyPropertyListener({JsonSerializer.Serialize(name)}, {arg});";
    }

    public string AllScripts() => string.Join("\n", Root.Select(kv => Script(kv.Key)).OfType<string>());

    public static string ButtonScript(string name) =>
        $"window.livelyPropertyListener && livelyPropertyListener({JsonSerializer.Serialize(name)}, true);";
}

sealed class WheelSafeTrackBar : TrackBar
{
    protected override void WndProc(ref Message m)
    {
        if (!Theme.ForwardWheel(this, m)) base.WndProc(ref m);
    }
}

// Settings panel built from LivelyProperties.json, like Lively's customize panel.
sealed class PropsPanel : UserControl
{
    public PropsPanel(LivelyProps props, Action<string> send, Action reset)
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(0, 4, 8, 4) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        foreach (var (name, node) in props.Root)
        {
            if (node is not JsonObject p) continue;
            var label = L.Prop((string?)p["text"] ?? name);
            var value = p["value"];
            if ((string?)p["type"] == "label") // Lively uses labels as section headings
            {
                var heading = new Label { Text = L.Prop((string?)value ?? ""), AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 12, 0, 4) };
                grid.Controls.Add(heading);
                grid.SetColumnSpan(heading, 2);
                continue;
            }
            void Change(JsonNode v) { props.Set(name, v); if (props.Script(name) is { } js) send(js); }

            Control? control;
            try
            {
                control = (string?)p["type"] switch
                {
                    "checkbox" => Checkbox(label, (bool?)value ?? false, Change),
                    "slider" => Slider(p, Change),
                    "dropdown" when p["items"] is JsonArray items =>
                        Combo(items.Select(i => L.Prop((string?)i ?? "")).ToArray(), (int?)value ?? 0, i => Change(i)),
                    "folderDropdown" => FolderCombo(props.Folder, p, Change),
                    "color" => ColorButton((string?)value ?? "#000000", Change),
                    "textbox" => TextInput((string?)value ?? "", Change),
                    "button" => Button((string?)value ?? label, () => send(LivelyProps.ButtonScript(name))),
                    _ => null,
                };
            }
            // A wallpaper's file can hold the wrong type (e.g. "value": "true" for a checkbox) or a bad color:
            // skip that one control instead of breaking the whole panel.
            catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException or IOException) { control = null; }
            if (control == null) continue;
            grid.Controls.Add(new Label { Text = p["type"]?.ToString() == "checkbox" ? "" : label, AutoSize = true, Anchor = AnchorStyles.Left });
            control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            grid.Controls.Add(control);
        }

        var resetButton = new Button { Text = L.T("Varsayılana dön", "Reset to defaults"), Dock = DockStyle.Bottom, Height = 32 };
        resetButton.Click += (_, _) => BeginInvoke(reset); // reset rebuilds this panel: let the click finish first
        Controls.Add(grid);
        Controls.Add(resetButton);
    }

    static CheckBox Checkbox(string text, bool value, Action<JsonNode> change)
    {
        var c = new CheckBox { Text = text, Checked = value, AutoSize = true };
        c.CheckedChanged += (_, _) => change(c.Checked);
        return c;
    }

    static Control Slider(JsonObject p, Action<JsonNode> change)
    {
        double min = (double?)p["min"] ?? 0, max = (double?)p["max"] ?? 100, step = (double?)p["step"] ?? 1;
        if (step <= 0) step = 1;      // would divide by zero
        if (max < min) max = min;     // TrackBar.Maximum can't be below Minimum
        bool whole = min % 1 == 0 && step % 1 == 0;
        var value = (double?)p["value"] ?? min;
        var bar = new WheelSafeTrackBar { Minimum = 0, Maximum = (int)Math.Round((max - min) / step), TickStyle = TickStyle.None, Width = 130, AutoSize = false, Height = 26 };
        bar.Value = Math.Clamp((int)Math.Round((value - min) / step), bar.Minimum, bar.Maximum);
        var text = new Label { AutoSize = true, Text = value.ToString(), Anchor = AnchorStyles.Left };
        bar.ValueChanged += (_, _) =>
        {
            var v = Math.Round(min + bar.Value * step, 6);
            text.Text = v.ToString();
            change(whole ? JsonValue.Create((long)v) : JsonValue.Create(v));
        };
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        row.Controls.Add(bar);
        row.Controls.Add(text);
        return row;
    }

    static ComboBox Combo(string[] items, int selected, Action<int> change)
    {
        var c = new DarkCombo();
        c.Items.AddRange(items);
        if (selected >= 0 && selected < items.Length) c.SelectedIndex = selected;
        c.SelectedIndexChanged += (_, _) => change(c.SelectedIndex);
        return c;
    }

    static ComboBox FolderCombo(string root, JsonObject p, Action<JsonNode> change)
    {
        var dir = Path.Combine(root, (string?)p["folder"] ?? "");
        var files = Directory.Exists(dir)
            ? ((string?)p["filter"] ?? "*.*").Split('|').SelectMany(f => Directory.GetFiles(dir, f)).Select(Path.GetFileName).OfType<string>().Order().ToArray()
            : [];
        var c = Combo(files, Array.IndexOf(files, (string?)p["value"]), _ => { });
        c.SelectedIndexChanged += (_, _) => change(files[c.SelectedIndex]);
        return c;
    }

    static Button ColorButton(string hex, Action<JsonNode> change)
    {
        var b = new Button { Text = hex, BackColor = ColorTranslator.FromHtml(hex), Width = 120, Tag = "color" }; // Tag: theme keeps its color
        b.Click += (_, _) =>
        {
            using var d = new ColorDialog { Color = b.BackColor, FullOpen = true };
            if (d.ShowDialog() != DialogResult.OK) return;
            b.BackColor = d.Color;
            b.Text = $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}";
            change(b.Text);
        };
        return b;
    }

    static TextBox TextInput(string value, Action<JsonNode> change)
    {
        var t = new TextBox { Text = value };
        t.Leave += (_, _) => change(t.Text);
        return t;
    }

    static Button Button(string text, Action click)
    {
        var b = new Button { Text = text, AutoSize = true };
        b.Click += (_, _) => click();
        return b;
    }
}
