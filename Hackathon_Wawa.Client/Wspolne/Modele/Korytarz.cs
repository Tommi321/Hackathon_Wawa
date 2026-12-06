using System.Text.Json.Serialization;

namespace Tarcza.Wspolne.Modele;

// ============================================================
// "Bezpieczny korytarz" – nawigacja ewakuacyjna omijająca strefy zagrożeń.
// Modele są wspólne dla logiki offline (Wspolne/Logika/Korytarz) i serwisu KorytarzService.
// ============================================================

// Jak zagrożenie zachowuje się w terenie – od tego zależy kształt strefy rażenia
[JsonConverter(typeof(JsonStringEnumConverter<RodzajZagrozenia>))]
public enum RodzajZagrozenia
{
    Nieokreslone,   // brak przypisania – rozpoznajemy po nazwie kategorii
    Brak,           // nie blokuje przejścia (awaria prądu, pogoda w całej dzielnicy, punkt pomocy…)
    Statyczne,      // wypadek, blokada drogi, zawalenie – okrągły bufor
    Zalanie,        // zalany wiadukt, podtopienie – większy okrągły bufor
    Pozar,          // dym niesiony wiatrem – smuga wydłużona z wiatrem
    Chemiczne       // wyciek chemiczny / gaz – najdłuższa smuga z wiatrem
}

// Punkty bezpieczne / krytyczne dostępne offline
[JsonConverter(typeof(JsonStringEnumConverter<TypPunktu>))]
public enum TypPunktu
{
    PunktZbiorki,
    Szpital,
    Schron,
    Studnia,     // studnie oligoceńskie (woda pitna bez wodociągów)
    Apteka
}

[JsonConverter(typeof(JsonStringEnumConverter<ZrodloTrasy>))]
public enum ZrodloTrasy
{
    Online,    // silnik routingu po sieci dróg (Valhalla / OpenRouteService przez backend)
    Offline    // lokalny graf widoczności – kierunek w linii prostej z ominięciem stref
}

[JsonConverter(typeof(JsonStringEnumConverter<ProfilTrasy>))]
public enum ProfilTrasy
{
    Pieszo,
    Samochodem
}

public readonly record struct PunktGeo(double Lat, double Lng);

// Aktualny wiatr z Open-Meteo. Kierunek: SKĄD wieje (meteorologicznie), 0 = z północy.
public sealed record Wiatr(double PredkoscMs, double KierunekZ, double? PorywyMs, DateTime PomiarUtc, DateTime PobranoUtc)
{
    // Dokąd niesie dym / chmurę
    public double KierunekDo => (KierunekZ + 180) % 360;

    // Do kształtu smugi bierzemy też porywy (ostrożnie: 60% porywu)
    public double PredkoscEfektywnaMs => Math.Max(PredkoscMs, (PorywyMs ?? 0) * 0.6);
}

// Strefa rażenia wygenerowana wokół zgłoszenia
public sealed record StrefaRazenia(
    string Id,                       // "z12" – zgłoszenie z serwera, "l<guid>" – Twoje niewysłane zgłoszenie
    int? ZgloszenieId,
    string Nazwa,                    // nazwa kategorii
    string Ikona,
    RodzajZagrozenia Rodzaj,
    PunktGeo Zrodlo,
    IReadOnlyList<PunktGeo> Obrys,   // zamknięty wielokąt (bez powtórzenia pierwszego punktu)
    bool ZaleznaOdWiatru,
    bool WiatrNieznany,              // brak danych o wietrze – strefa zachowawcza (okrąg o pełnym zasięgu)
    bool Potwierdzona,               // potwierdzone przez mieszkańców lub moderatora
    double ZasiegM,                  // najdalszy punkt strefy od źródła
    string Opis);

// Punkt bezpieczny (schron, szpital, punkt zbiórki, studnia, apteka)
public sealed class PunktBezpieczny
{
    public string Id { get; set; } = "";

    public TypPunktu Typ { get; set; }

    public string Nazwa { get; set; } = "";

    public double Lat { get; set; }

    public double Lng { get; set; }

    public string? Adres { get; set; }

    public string? Godziny { get; set; }
}

// Paczka punktów zapisana w aplikacji (wwwroot/dane/poi-warszawa.json) albo w pamięci telefonu
public sealed class BazaPunktow
{
    public DateTime Pobrano { get; set; }

    public string Zrodlo { get; set; } = "";

    // [zach, płd, wsch, płn]
    public double[]? Obszar { get; set; }

    public List<PunktBezpieczny> Punkty { get; set; } = new();
}

public sealed record KrokTrasy(string Instrukcja, double DystansM, PunktGeo Poczatek);

public sealed record TrasaEwakuacji(
    PunktBezpieczny Cel,
    PunktGeo Start,
    IReadOnlyList<PunktGeo> Punkty,
    double DystansM,
    double CzasS,
    ZrodloTrasy Zrodlo,
    string Silnik,
    IReadOnlyList<KrokTrasy> Kroki,
    IReadOnlyList<string> PrzecinaStrefy,   // nazwy stref, przez które trasa jednak przechodzi
    bool StartWStrefie,
    DateTime WyznaczonoUtc);

// ---------- Kontrakt z backendem: POST api/korytarz/trasa ----------

public sealed class ZapytanieTrasy
{
    public PunktGeo Start { get; set; }

    // Kilka najbliższych celów – serwer wybiera ten z najkrótszym czasem dojścia
    public List<CelTrasy> Cele { get; set; } = new();

    // Wielokąty do ominięcia: lista pierścieni [ {lat,lng}, … ]
    public List<List<PunktGeo>> Omijaj { get; set; } = new();

    public ProfilTrasy Profil { get; set; } = ProfilTrasy.Pieszo;
}

public sealed record CelTrasy(string Id, double Lat, double Lng);

public sealed class OdpowiedzTrasy
{
    public string CelId { get; set; } = "";

    public List<PunktGeo> Punkty { get; set; } = new();

    public double DystansM { get; set; }

    public double CzasS { get; set; }

    public List<KrokOdpowiedzi> Kroki { get; set; } = new();

    public string Silnik { get; set; } = "";

    // Strefy, których serwer nie mógł przekazać silnikowi (limit) – klient i tak sprawdza trasę
    public int PominieteStrefy { get; set; }
}

public sealed class KrokOdpowiedzi
{
    public string Instrukcja { get; set; } = "";

    public double DystansM { get; set; }

    public double Lat { get; set; }

    public double Lng { get; set; }
}
