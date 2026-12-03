using System.Runtime.InteropServices;
using System.Text.Json;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Livli;

// The track Windows shows in its media flyout (Spotify, browsers, media players), in the JSON shape
// Lively passes to livelyCurrentTrack: {"Title","Artist","AlbumArtist","AlbumTitle","Thumbnail"(base64)} or "null".
// Event driven: Windows tells us when the track changes, nothing is polled.
sealed class NowPlaying
{
    GlobalSystemMediaTransportControlsSessionManager? manager;
    GlobalSystemMediaTransportControlsSession? session;
    readonly SynchronizationContext ui;

    public string Json { get; private set; } = "null";
    public event Action? Changed; // raised on the UI thread

    public NowPlaying(SynchronizationContext ui) => this.ui = ui;

    public bool Started => manager != null;

    public async Task StartAsync()
    {
        if (manager != null) return;
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.CurrentSessionChanged += (_, _) => Watch();
        Watch();
    }

    void Watch()
    {
        if (session != null)
        {
            session.MediaPropertiesChanged -= OnChanged;
            session.PlaybackInfoChanged -= OnChanged;
        }
        session = manager?.GetCurrentSession();
        if (session != null)
        {
            session.MediaPropertiesChanged += OnChanged;
            session.PlaybackInfoChanged += OnChanged;
        }
        _ = RefreshAsync();
    }

    void OnChanged(GlobalSystemMediaTransportControlsSession s, object e) => _ = RefreshAsync();

    async Task RefreshAsync()
    {
        string json = "null";
        try
        {
            if (session is { } s && s.GetPlaybackInfo()?.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                                                                              or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
            {
                var p = await s.TryGetMediaPropertiesAsync();
                if (p != null && !string.IsNullOrEmpty(p.Title))
                {
                    string? thumb = null;
                    if (p.Thumbnail != null)
                    {
                        using var stream = await p.Thumbnail.OpenReadAsync();
                        if (stream.Size is > 0 and < 8 * 1024 * 1024) // album art; ignore absurd sizes
                        {
                            using var reader = new DataReader(stream);
                            await reader.LoadAsync((uint)stream.Size);
                            var bytes = new byte[stream.Size];
                            reader.ReadBytes(bytes);
                            thumb = Convert.ToBase64String(bytes);
                        }
                    }
                    json = JsonSerializer.Serialize(new { p.Title, p.Artist, p.AlbumArtist, p.AlbumTitle, Thumbnail = thumb });
                }
            }
        }
        // The player can close mid-read; report "nothing playing" rather than fail.
        catch (Exception e) when (e is COMException or InvalidOperationException or ObjectDisposedException) { json = "null"; }

        ui.Post(_ =>
        {
            if (json == Json) return;
            Json = json;
            Changed?.Invoke();
        }, null);
    }
}
