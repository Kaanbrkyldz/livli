namespace Livli;

// Turns the latest mono samples into Lively's 128-band audio array (values 0..1, low frequencies first).
public sealed class AudioSpectrum
{
    public const int Size = 1024, Bands = 128;

    static readonly double[] Hann = Enumerable.Range(0, Size)
        .Select(i => 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Size - 1))).ToArray();

    readonly double[] re = new double[Size], im = new double[Size];
    readonly float[] bands = new float[Bands];

    // samples: Size mono samples, oldest first. Returns the shared band array (copy it if you keep it).
    public float[] Compute(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i < Size; i++) { re[i] = samples[i] * Hann[i]; im[i] = 0; }
        Fft(re, im);
        for (int b = 0; b < Bands; b++)
        {
            int k = b + 1; // skip DC
            // x2 for the one-sided spectrum, x2 for the Hann window's amplitude loss: a full-scale sine -> 1.
            var mag = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) * 4 / Size;
            // sqrt lifts quiet bands so normal music isn't near zero; fast attack, slow fall like a VU meter.
            // shortcut: scaling tuned by eye, not matched to Lively's exact numbers; tweak here if a wallpaper looks too weak or strong.
            var v = (float)Math.Min(1, Math.Sqrt(mag));
            bands[b] = Math.Max(v, bands[b] * 0.8f);
        }
        return bands;
    }

    public void Reset() => Array.Clear(bands);

    // In-place iterative radix-2 FFT (length must be a power of two).
    static void Fft(double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len, wr = Math.Cos(ang), wi = Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int j = 0; j < len / 2; j++)
                {
                    int a = i + j, b = a + len / 2;
                    double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti;
                    re[a] += tr; im[a] += ti;
                    (cr, ci) = (cr * wr - ci * wi, cr * wi + ci * wr);
                }
            }
        }
    }
}
