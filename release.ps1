# Yeni sürüm yayımlar: Livli.exe'yi derler, kodu GitHub'a gönderir ve "v<sürüm>" release'ini oluşturur.
# Arkadaşların Livli'si bunu "Güncellemeleri denetle" ile (ve açılışta kendiliğinden) görür.
# Kullanım:  .\release.ps1 1.0.1 "Neler değişti"
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Notes = ""
)
# No $ErrorActionPreference='Stop': git/gh write progress to stderr, which PowerShell 5.1 would treat as errors.
# Each step checks $LASTEXITCODE instead.
$repo = "Kaanbrkyldz/livli"

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Sürüm 1.2.3 biçiminde olmalı (verilen: $Version)" }
gh release view "v$Version" --repo $repo *> $null
if ($LASTEXITCODE -eq 0) { throw "v$Version zaten yayımlanmış; daha büyük bir sürüm numarası ver." }
if (git status --porcelain) { throw "Kaydedilmemiş değişiklikler var. Önce commit et (git add -A; git commit -m '...')." }

dotnet run --project tests/SelfTest -c Release
if ($LASTEXITCODE) { throw "Testler geçmedi." }

# Tek dosya, .NET kurulumu gerektirmez (self-contained), sıkıştırılmış.
Remove-Item -Recurse -Force publish -ErrorAction SilentlyContinue
dotnet publish Livli.csproj -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -p:Version=$Version -o publish
if ($LASTEXITCODE) { throw "Derleme başarısız." }

git push origin HEAD
if ($LASTEXITCODE) { throw "git push başarısız." }
if (-not $Notes) { $Notes = "Livli v$Version" }
gh release create "v$Version" "publish\Livli.exe" --repo $repo --target (git rev-parse HEAD) --title "Livli v$Version" --notes $Notes
if ($LASTEXITCODE) { throw "Release oluşturulamadı." }
Write-Host "Yayımlandı: https://github.com/$repo/releases/tag/v$Version"
