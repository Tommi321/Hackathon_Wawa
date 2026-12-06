# Przygotowuje mapę wektorową Warszawy do pracy offline (format PMTiles, schemat Protomaps):
#   Hackathon_Wawa.Client/wwwroot/mapy/warszawa.pmtiles
# Aplikacja pobiera ten plik przyciskiem "Mapa offline" i trzyma go w IndexedDB telefonu.
#
# Uruchom z katalogu repozytorium:  powershell -ExecutionPolicy Bypass -File tools/przygotuj-mape-offline.ps1
#
# Co robi:
#   1. pobiera narzędzie go-pmtiles (https://github.com/protomaps/go-pmtiles) do tools/bin,
#   2. znajduje najnowszy dzienny build mapy świata Protomaps (https://build.protomaps.com),
#   3. wycina z niego tylko obszar Warszawy (zapytania HTTP Range – nie pobiera całego świata).
# Dane: (c) OpenStreetMap contributors (ODbL), schemat i build: Protomaps.

param(
    [string]$Obszar = "20.85,52.09,21.28,52.37",   # zach, płd, wsch, płn
    [int]$MaksZoom = 15,
    [string]$Wyjscie = "$PSScriptRoot/../Hackathon_Wawa.Client/wwwroot/mapy/warszawa.pmtiles"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$bin = Join-Path $PSScriptRoot "bin"
$exe = Join-Path $bin "pmtiles.exe"
if (-not (Test-Path $exe)) {
    Write-Host "Pobieram go-pmtiles..."
    New-Item -ItemType Directory -Force $bin | Out-Null
    $wydanie = Invoke-RestMethod "https://api.github.com/repos/protomaps/go-pmtiles/releases/latest" -UserAgent "tarcza-mapa"
    $architektura = if ($env:PROCESSOR_ARCHITECTURE -eq "ARM64") { "Windows_arm64" } else { "Windows_x86_64" }
    $paczka = $wydanie.assets | Where-Object { $_.name -like "*$architektura.zip" } | Select-Object -First 1
    if (-not $paczka) { throw "Nie znaleziono go-pmtiles dla $architektura." }
    $zip = Join-Path $bin $paczka.name
    Invoke-WebRequest $paczka.browser_download_url -OutFile $zip -UseBasicParsing
    Expand-Archive $zip -DestinationPath $bin -Force
    Remove-Item $zip
}

# Najnowszy dzienny build (nie każdy dzień ma build)
$zrodlo = $null
for ($i = 0; $i -lt 14 -and -not $zrodlo; $i++) {
    $dzien = (Get-Date).ToUniversalTime().AddDays(-$i).ToString("yyyyMMdd")
    $url = "https://build.protomaps.com/$dzien.pmtiles"
    try {
        Invoke-WebRequest $url -Method Head -UseBasicParsing | Out-Null
        $zrodlo = $url
    }
    catch { }
}
if (-not $zrodlo) { throw "Nie znaleziono buildu Protomaps z ostatnich 14 dni." }

$katalog = Split-Path $Wyjscie
New-Item -ItemType Directory -Force $katalog | Out-Null
Write-Host "Wycinam Warszawę z $zrodlo (zoom do $MaksZoom)..."
& $exe extract $zrodlo $Wyjscie "--bbox=$Obszar" "--maxzoom=$MaksZoom"
if ($LASTEXITCODE -ne 0) { throw "pmtiles extract zakończył się błędem $LASTEXITCODE." }

$rozmiar = [math]::Round((Get-Item $Wyjscie).Length / 1MB, 1)
Write-Host "Gotowe: $Wyjscie ($rozmiar MB)"
