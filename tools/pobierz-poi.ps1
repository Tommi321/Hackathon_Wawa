# Pobiera z OpenStreetMap (Overpass API) punkty krytyczne dla Warszawy i zapisuje je
# w formacie aplikacji: Hackathon_Wawa.Client/wwwroot/dane/poi-warszawa.json
# Plik trafia do aplikacji i service worker trzyma go offline (pierwsze uruchomienie bez sieci).
#
# Uruchom z katalogu repozytorium:  powershell -ExecutionPolicy Bypass -File tools/pobierz-poi.ps1
#
# Dane: (c) OpenStreetMap contributors, licencja ODbL – atrybucja jest w aplikacji.
# Schrony: OSM praktycznie ich nie zawiera (obiekty "bunker" w Warszawie to ruiny historyczne),
# dlatego bierzemy tylko emergency=shelter. Oficjalną listę miejsc schronienia (PSP / urząd miasta)
# można dołączyć jako plik tools/schrony-oficjalne.json w tym samym formacie co "punkty" poniżej.

param(
    [string]$Obszar = "52.09,20.85,52.37,21.28",   # płd, zach, płn, wsch
    [string]$Wyjscie = "$PSScriptRoot/../Hackathon_Wawa.Client/wwwroot/dane/poi-warszawa.json"
)

$ErrorActionPreference = "Stop"
$niezmienna = [Globalization.CultureInfo]::InvariantCulture

$zapytanie = @"
[out:csv(::type,::id,::lat,::lon,amenity,emergency,man_made,drinking_water,access,name,description,"addr:street","addr:housenumber",opening_hours;true;"\t")][timeout:120];
(
  nwr["amenity"="hospital"]($Obszar);
  nwr["amenity"="pharmacy"]($Obszar);
  nwr["emergency"="assembly_point"]($Obszar);
  nwr["emergency"="shelter"]($Obszar);
  nwr["man_made"="water_well"]["name"~"oligoce",i]($Obszar);
  nwr["man_made"="water_well"]["description"~"oligoce",i]($Obszar);
  nwr["man_made"="water_well"]["drinking_water"="yes"]($Obszar);
  nwr["amenity"="drinking_water"]["name"~"oligoce",i]($Obszar);
);
out center;
"@

# Publiczne serwery bywają przeciążone (502/504) – próbujemy kilku, z rosnącą przerwą
$serwery = @("https://overpass-api.de/api/interpreter", "https://overpass.kumi.systems/api/interpreter", "https://maps.mail.ru/osm/tools/overpass/api/interpreter")
$tekst = $null
$przerwa = 5
for ($proba = 0; $proba -lt 8 -and -not $tekst; $proba++) {
    $serwer = $serwery[$proba % $serwery.Count]
    Write-Host "Pobieram dane z $serwer ..."
    try {
        $odpowiedz = Invoke-WebRequest -UseBasicParsing -Method Post -Uri $serwer `
            -UserAgent "tarcza-poi/1.0" -Body @{ data = $zapytanie } -TimeoutSec 180
        $tekst = [Text.Encoding]::UTF8.GetString($odpowiedz.RawContentStream.ToArray())
        # Błąd Overpass przychodzi jako strona HTML ze statusem 200 – to nie są dane
        if (-not $tekst.StartsWith("@type")) { $tekst = $null; throw "serwer zwrócił błąd zamiast danych" }
    }
    catch {
        Write-Host "  nie udało się ($($_.Exception.Message.Split([Environment]::NewLine)[0])), ponawiam za $przerwa s"
        Start-Sleep -Seconds $przerwa
        $przerwa *= 2
    }
}
if (-not $tekst) { throw "Żaden serwer Overpass nie odpowiedział. Spróbuj później." }
$wiersze = $tekst | ConvertFrom-Csv -Delimiter "`t"

function Get-TypPunktu($w) {
    if ($w.amenity -eq "hospital") { return "Szpital" }
    if ($w.amenity -eq "pharmacy") { return "Apteka" }
    if ($w.emergency -eq "assembly_point") { return "PunktZbiorki" }
    if ($w.emergency -eq "shelter") { return "Schron" }
    if ($w.man_made -eq "water_well" -or $w.amenity -eq "drinking_water") {
        if ($w.access -in @("private", "no")) { return $null }
        return "Studnia"
    }
    return $null
}

function Get-NazwaDomyslna($typ) {
    switch ($typ) {
        "Szpital" { "Szpital" }
        "Apteka" { "Apteka" }
        "PunktZbiorki" { "Punkt zbiórki" }
        "Schron" { "Miejsce schronienia" }
        "Studnia" { "Studnia oligoceńska" }
    }
}

$punkty = New-Object System.Collections.Generic.List[object]
$widziane = @{}
foreach ($w in $wiersze) {
    $typ = Get-TypPunktu $w
    if (-not $typ -or -not $w.'@lat') { continue }
    $id = $w.'@type'.Substring(0, 1) + $w.'@id'
    if ($widziane.ContainsKey($id)) { continue }
    $widziane[$id] = $true

    $adres = (@($w.'addr:street', $w.'addr:housenumber') | Where-Object { $_ }) -join " "
    $punkty.Add([ordered]@{
        id      = $id
        typ     = $typ
        nazwa   = if ($w.name) { $w.name } else { Get-NazwaDomyslna $typ }
        lat     = [math]::Round([double]::Parse($w.'@lat', $niezmienna), 6)
        lng     = [math]::Round([double]::Parse($w.'@lon', $niezmienna), 6)
        adres   = if ($adres) { $adres } else { $null }
        godziny = if ($w.opening_hours) { $w.opening_hours } else { $null }
    })
}

$oficjalne = "$PSScriptRoot/schrony-oficjalne.json"
if (Test-Path $oficjalne) {
    $dodatkowe = Get-Content $oficjalne -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($p in $dodatkowe) { $punkty.Add($p) }
    Write-Host "Dołączono $(@($dodatkowe).Count) punktów z pliku schrony-oficjalne.json"
}

$granice = $Obszar.Split(",") | ForEach-Object { [double]::Parse($_, $niezmienna) }
$baza = [ordered]@{
    pobrano = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    zrodlo  = "OpenStreetMap (ODbL) przez Overpass API"
    obszar  = @($granice[1], $granice[0], $granice[3], $granice[2])   # zach, płd, wsch, płn
    punkty  = $punkty
}

$katalog = Split-Path $Wyjscie
if (-not (Test-Path $katalog)) { New-Item -ItemType Directory -Force $katalog | Out-Null }
$json = $baza | ConvertTo-Json -Depth 5 -Compress
[IO.File]::WriteAllText((Resolve-Path $katalog).Path + "/" + (Split-Path $Wyjscie -Leaf), $json, (New-Object Text.UTF8Encoding($false)))

$punkty | Group-Object { $_.typ } | ForEach-Object { Write-Host ("{0,-14} {1}" -f $_.Name, $_.Count) }
Write-Host "Zapisano $($punkty.Count) punktów do $Wyjscie"
