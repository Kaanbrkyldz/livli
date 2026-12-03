# Livli

Windows için hafif, hareketli (web/HTML) duvar kağıdı uygulaması. Lively Wallpaper duvar kağıtlarını açar ama çok daha az işlemci ve ekran kartı kullanır.

## İndir

**[Livli.exe'yi indir](https://github.com/Kaanbrkyldz/livli/releases/latest/download/Livli.exe)**, bir klasöre koy (ör. Belgeler) ve çalıştır. Kurulum ya da .NET gerekmez (tek dosya, ~70 MB).

- Windows 10 / 11 (64 bit). WebView2 Windows'ta zaten yüklüdür.
- İmzasız bir program olduğu için Windows ilk açılışta "Bilgisayarınız korundu" diyebilir: **Ek bilgi → Yine de çalıştır**.
- Güncellemeler: Livli açılışta yeni sürüm olup olmadığına bakar; pencerede **Güncellemeleri denetle** düğmesi de var. Tek tıkla indirip kendini günceller.

## Neden daha hafif?

- Tam ekran ya da ekranı kaplayan bir pencere (oyun, video) varken o monitördeki duvar kağıdı tamamen durur.
- Animasyonlar varsayılan olarak 30 FPS ile sınırlı (15 / 30 / 60 seçilebilir).
- Müzik tepkisi yalnızca ses çalarken ve duvar kağıdı görünürken çalışır; sessizken sıfır yük.
- Gereksiz tarayıcı servisleri (çeviri, senkronizasyon, eklentiler...) kapalı.

## Duvar kağıdı ekleme

Livli'yi aç → **+ Klasör ekle** ile içinde `index.html` ya da `LivelyInfo.json` olan bir klasör seç (Lively duvar kağıtları olduğu gibi çalışır), ya da **+ HTML dosyası ekle**.
`%LOCALAPPDATA%\Livli\Library` klasörüne konan duvar kağıtları kütüphanede kendiliğinden görünür. Lively kuruluysa onun kütüphanesi de görünür.

Duvar kağıdı bulabileceğin yerler:
- [rocksdanister'ın Lively duvar kağıtları](https://github.com/rocksdanister?tab=repositories) (rain, snow, audio-visualizer-wallpaper, WebGL-Fluid-Simulation ...)
- GitHub'da [`LivelyInfo.json` içeren projeler](https://github.com/search?q=path%3A**%2FLivelyInfo.json&type=code)

## Geliştirme

```powershell
dotnet build -c Release                     # bin\Release\net8.0-windows\Livli.exe
dotnet run --project tests/SelfTest -c Release
node tests/fps-throttle.test.mjs
.\release.ps1 1.0.1 "Neler değişti"         # yeni sürüm yayımla
```
