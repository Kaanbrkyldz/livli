using System.Runtime.InteropServices;
using NAudio.Wave;

namespace Livli;

// Records what the speakers play (WASAPI loopback). Windows sends no packets while nothing plays,
// so this costs nothing during silence.
sealed class AudioCapture : IDisposable
{
    readonly object gate = new();
    readonly float[] ring = new float[AudioSpectrum.Size];
    int pos, channels;
    long lastData;
    float peak;
    WasapiLoopbackCapture? capture;

    public bool Running => capture != null;
    public bool Faulted { get; private set; } // device removed/changed: caller restarts

    public void Start()
    {
        if (capture != null) return;
        Faulted = false;
        var c = new WasapiLoopbackCapture();
        // shortcut: only the shared-mode float mix format (Windows' default) is handled; other formats stay silent.
        if (c.WaveFormat.Encoding != WaveFormatEncoding.IeeeFloat) { c.Dispose(); return; }
        channels = c.WaveFormat.Channels;
        c.DataAvailable += OnData;
        c.RecordingStopped += (_, _) => { if (capture == c) Faulted = true; };
        capture = c;
        c.StartRecording();
    }

    public void Stop()
    {
        var c = capture;
        capture = null;
        if (c == null) return;
        c.DataAvailable -= OnData;
        c.StopRecording();
        c.Dispose();
    }

    void OnData(object? sender, WaveInEventArgs e)
    {
        var floats = MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, e.BytesRecorded));
        lock (gate)
        {
            for (int i = 0; i + channels <= floats.Length; i += channels)
            {
                float sum = 0;
                for (int ch = 0; ch < channels; ch++) sum += floats[i + ch];
                var mono = sum / channels;
                ring[pos] = mono;
                pos = (pos + 1) % ring.Length;
                peak = Math.Max(peak, Math.Abs(mono));
            }
            lastData = Environment.TickCount64;
        }
    }

    // Copies the latest samples (oldest first) into dest. False when nothing audible played since the last read.
    public bool TryRead(float[] dest)
    {
        lock (gate)
        {
            var audible = Environment.TickCount64 - lastData < 250 && peak > 1e-4f;
            peak = 0;
            if (!audible) return false;
            int tail = ring.Length - pos;
            Array.Copy(ring, pos, dest, 0, tail);
            Array.Copy(ring, 0, dest, tail, pos);
            return true;
        }
    }

    public void Dispose() => Stop();
}
