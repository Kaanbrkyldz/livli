namespace Livli;

// App language. Livli's own texts are written as T("Türkçe", "English"); wallpaper settings come in English
// (from each wallpaper's LivelyProperties.json) and are shown in Turkish through the Words table.
static class L
{
    public static bool English { get; set; }

    public static string T(string tr, string en) => English ? en : tr;

    // shortcut: exact-match table for the wallpapers in our library; unknown labels stay as the wallpaper wrote them.
    public static string Prop(string text) => !English && Words.TryGetValue(text.Trim(), out var tr) ? tr : text;

    static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        // Shared
        ["Appearance"] = "Görünüm", ["Audio"] = "Ses", ["Background"] = "Arka plan", ["Background Image"] = "Arka plan resmi",
["Background settings"] = "Arka plan ayarları", ["Blur"] = "Bulanıklık",
        ["Brightness"] = "Parlaklık", ["Camera"] = "Kamera", ["Color"] = "Renk", ["Colors:"] = "Renkler:", ["Cursor"] = "İmleç",
        ["Enable"] = "Etkinleştir", ["High"] = "Yüksek", ["Image"] = "Resim", ["Images:"] = "Resimler:", ["Intensity"] = "Yoğunluk",
        ["Left"] = "Sol", ["Low"] = "Düşük", ["Medium"] = "Orta", ["None"] = "Yok", ["Normal"] = "Normal", ["Off"] = "Kapalı",
        ["Overlay"] = "Kaplama", ["Performance"] = "Performans", ["Quality"] = "Kalite", ["Right"] = "Sağ", ["Saturation"] = "Doygunluk",
        ["Show clock"] = "Saati göster", ["Size"] = "Boyut", ["Speed"] = "Hız", ["Text"] = "Metin", ["Type"] = "Tür",
        ["Very High"] = "Çok yüksek", ["Very Low"] = "Çok düşük", ["Window"] = "Pencere", ["Zoom"] = "Yakınlaştırma",
        ["Random"] = "Rastgele", ["Simple"] = "Basit", ["Square"] = "Kare", ["Stretch"] = "Uzat", ["Fill"] = "Doldur",
        ["Contain"] = "Sığdır", ["Cover"] = "Kapla", ["Choose a Fit"] = "Yerleşim seç", ["Horizontal"] = "Yatay", ["Vertical"] = "Dikey",
        ["Debug"] = "Hata ayıklama", ["Gradient"] = "Renk geçişi", ["Noise"] = "Gürültü", ["Waves"] = "Dalgalar", ["Lines"] = "Çizgiler",
        ["24 Fps cap"] = "24 FPS sınırı", ["30 Fps cap"] = "30 FPS sınırı", ["30FPS Lock"] = "30 FPS kilidi",

        // Animated Clock
        ["Character that separates numbers (hours, minutes, seconds)"] = "Sayıları ayıran karakter (saat, dakika, saniye)",
        ["Clock Size (Absolute - always stay the same)"] = "Saat boyutu (sabit, hep aynı kalır)",
        ["Clock Size (Relative - resizes with the window/screen)"] = "Saat boyutu (göreli, ekranla büyür/küçülür)",
        ["Clock settings"] = "Saat ayarları", ["Clock's animation speed"] = "Saat animasyon hızı",
        ["Show clock 12-hour value"] = "Saati 12 saat biçiminde göster", ["Show seconds"] = "Saniyeyi göster",
        ["Use absolute value for clock size"] = "Saat boyutu için sabit değer kullan",

        // Between Planets
        ["120 · High refresh"] = "120 · Yüksek yenileme", ["144 · High refresh"] = "144 · Yüksek yenileme",
        ["20 · Power saving"] = "20 · Güç tasarrufu", ["30 · Balanced"] = "30 · Dengeli", ["60 · Smooth"] = "60 · Akıcı", ["90 · High"] = "90 · Yüksek",
        ["Black hole accretion disk (artistic)"] = "Kara delik yığılma diski (sanatsal)", ["Deep-space probes · 6"] = "Derin uzay sondaları · 6",
        ["Frame rate"] = "Kare hızı", ["Long-tailed comet"] = "Uzun kuyruklu kuyruklu yıldız", ["Match display"] = "Ekrana uy",
        ["Meteor effects"] = "Meteor efektleri", ["Milky Way starfield"] = "Samanyolu yıldız alanı", ["Mouse interaction"] = "Fare etkileşimi",
        ["Orbital periods"] = "Yörünge süreleri", ["Planetary moons"] = "Gezegen uyduları",
        ["Scenic: compressed period differences"] = "Seyirlik: süre farkları sıkıştırılmış",
        ["Show orbit lines"] = "Yörünge çizgilerini göster", ["Show planet names"] = "Gezegen adlarını göster", ["Solar activity"] = "Güneş etkinliği",
        ["True scale: shared simulation time"] = "Gerçek ölçek: ortak simülasyon zamanı",

        // Circle Audio Visualizer
        ["Background image blur"] = "Arka plan resmi bulanıklığı", ["Background stars:"] = "Arka plan yıldızları:", ["Bar glow"] = "Çubuk parıltısı",
        ["Bar length"] = "Çubuk uzunluğu", ["Bar width"] = "Çubuk genişliği", ["Bars:"] = "Çubuklar:", ["Bass compensation"] = "Bas dengeleme",
        ["Bottom color"] = "Alt renk", ["Center image"] = "Orta resim", ["Center image scale"] = "Orta resim ölçeği", ["Color lightness"] = "Renk açıklığı",
        ["Color saturation"] = "Renk doygunluğu", ["Horizontal location"] = "Yatay konum", ["Inner circle reactivity"] = "İç halka tepkisi",
        ["Rounded bars"] = "Yuvarlak çubuklar", ["Shadow blur"] = "Gölge bulanıklığı", ["Shadow horizontal offset"] = "Gölge yatay kayması",
        ["Shadow opacity"] = "Gölge opaklığı", ["Shadow vertical offset"] = "Gölge dikey kayması", ["Shake radius"] = "Sallanma yarıçapı",
        ["Shake speed"] = "Sallanma hızı", ["Show background stars"] = "Arka plan yıldızlarını göster", ["Show center image"] = "Orta resmi göster",
        ["Star blur"] = "Yıldız bulanıklığı", ["Star color"] = "Yıldız rengi", ["Star glow"] = "Yıldız parıltısı", ["Star opacity"] = "Yıldız opaklığı",
        ["Top color"] = "Üst renk", ["Vertical location"] = "Dikey konum", ["Visualizer location:"] = "Görselleştirici konumu:",
        ["Visualizer shadow:"] = "Görselleştirici gölgesi:", ["Visualizer shake/wobble:"] = "Görselleştirici sallanması:", ["Visualizer size"] = "Görselleştirici boyutu",

        // Enchanted Cursor
        ["Background Noise"] = "Arka plan gürültüsü", ["Characters"] = "Karakterler", ["Distortion"] = "Bozulma", ["Fade Speed"] = "Solma hızı",
        ["Font Name"] = "Yazı tipi", ["Font Size"] = "Yazı boyutu", ["Radius"] = "Yarıçap", ["Rainbow Speed"] = "Gökkuşağı hızı",
        ["Random Brightness"] = "Rastgele parlaklık", ["Screen Saturation"] = "Ekran doygunluğu", ["Sync Noise Color"] = "Gürültü rengini eşitle",

        // Fluids
        ["Bloom"] = "Işıma", ["Bloom Intensity"] = "Işıma yoğunluğu", ["Bloom Threshold"] = "Işıma eşiği", ["Colorful"] = "Renkli",
        ["Density Diffusion"] = "Yoğunluk dağılımı", ["Image/WebM Video"] = "Resim/WebM video", ["Pressure"] = "Basınç",
        ["Random Splats"] = "Rastgele sıçramalar", ["Shading"] = "Gölgelendirme", ["Sim Resolution"] = "Simülasyon çözünürlüğü",
        ["Simulation"] = "Simülasyon", ["Splat Radius"] = "Sıçrama yarıçapı", ["Sunray Weight"] = "Güneş ışını ağırlığı", ["Sunrays"] = "Güneş ışınları",
        ["Velocity Diffusion"] = "Hız dağılımı", ["Visualiser"] = "Görselleştirici", ["Vorticity"] = "Girdap",

        // Fluids Lite (Livli's optimized Fluids)
        ["Optimization"] = "Optimizasyon", ["Render Scale"] = "Çizim çözünürlüğü", ["Sleep When Idle"] = "Boştayken uyu",

        // Koi Pond
        ["Enable Feeding on Click"] = "Tıklayınca yem ver", ["Enable Light Caustics"] = "Su ışık yansımalarını aç",
        ["Fish Avoid Cursor (Shy)"] = "Balıklar imleçten kaçsın (utangaç)", ["Fish Color Theme"] = "Balık renk teması",
        ["Fish Size Multiplier"] = "Balık boyutu çarpanı", ["Fish Speed Multiplier"] = "Balık hızı çarpanı", ["Monochrome"] = "Tek renk",
        ["Neon"] = "Neon", ["Number of Koi"] = "Koi sayısı", ["Ripple Strength"] = "Dalga gücü", ["Traditional"] = "Geleneksel",
        ["Water Color Hue"] = "Su rengi tonu",

        // Living Room / Music TV / Music Tunnel
        ["Picture Frame"] = "Resim çerçevesi", ["Album Backdrop"] = "Albüm arka planı", ["Scaling"] = "Ölçekleme",

        // Matrix Rain (both)
        ["Font Color"] = "Yazı rengi", ["Rainbow"] = "Gökkuşağı", ["Enable Rainbow"] = "Gökkuşağını aç", ["Falling Delay (ms)"] = "Düşme gecikmesi (ms)",
        ["Font Family"] = "Yazı tipi", ["Primary Color"] = "Ana renk", ["Raining Characters"] = "Yağan karakterler",
        ["Special Character Color"] = "Özel karakter rengi", ["Special Characters"] = "Özel karakterler", ["Text Size"] = "Yazı boyutu",
        ["Color 1"] = "Renk 1", ["Color 2"] = "Renk 2", ["Color 3"] = "Renk 3", ["Color 4"] = "Renk 4", ["Color 5"] = "Renk 5",
        ["Color 6"] = "Renk 6", ["Color 7"] = "Renk 7",

        // Media Parallax
        ["Amplitude"] = "Genlik", ["Center-split"] = "Ortadan bölünmüş", ["Concentrated"] = "Yoğunlaşmış", ["Dot size"] = "Nokta boyutu",
        ["Keep original"] = "Orijinali koru", ["Parallax"] = "Paralaks", ["Spectrum mode"] = "Spektrum modu", ["Spectrum settings"] = "Spektrum ayarları",

        // Motion Gradient
        ["Circular"] = "Dairesel", ["Clock Format"] = "Saat biçimi", ["Clock Text Size"] = "Saat yazı boyutu", ["Date Format"] = "Tarih biçimi",
        ["Date Text Size"] = "Tarih yazı boyutu", ["Day Text Size"] = "Gün yazı boyutu", ["Domain Warping"] = "Alan bükme",
        ["FBM Noise"] = "FBM gürültüsü", ["Mesh Grid"] = "Ağ ızgarası", ["Mesh Static"] = "Sabit ağ", ["Sharp Bézier"] = "Keskin Bézier",
        ["Simplex Noise"] = "Simplex gürültüsü", ["Smooth Noise"] = "Yumuşak gürültü", ["Soft Bézier"] = "Yumuşak Bézier",
        ["Value Noise"] = "Değer gürültüsü", ["Voronoi Noise"] = "Voronoi gürültüsü", ["Warp Ratio"] = "Bükme oranı", ["Warp Shape"] = "Bükme şekli",
        ["Warp Size"] = "Bükme boyutu", ["Worley Noise"] = "Worley gürültüsü",

        // Rain / Snow
        ["Background (.jpg, .png, .webm)"] = "Arka plan (.jpg, .png, .webm)", ["Blur Intensity"] = "Bulanıklık yoğunluğu",
        ["Blur Quality"] = "Bulanıklık kalitesi", ["Lightning"] = "Şimşek", ["Panning"] = "Kaydırma", ["Post Processing"] = "Son işleme",
        ["Depth"] = "Derinlik", ["Layers"] = "Katmanlar", ["Width"] = "Genişlik",

        // AudiOrbits
        ["Zoom speed"] = "Yakınlaşma hızı", ["Rotation speed"] = "Dönme hızı", ["Strength"] = "Güç", ["Particle Main"] = "Ana parçacık",
        ["Particle Secondary"] = "İkincil parçacık", ["Particle Mode"] = "Parçacık modu", ["Automatic"] = "Otomatik", ["Single"] = "Tek",
        ["Gradiant"] = "Renk geçişi", ["Range (random)"] = "Aralık (rastgele)", ["Range (audio)"] = "Aralık (sese göre)",
    };
}
