# Tarcza – społeczna mapa zagrożeń na telefon

**BEST Hacking League · Cyfrowa Tarcza: Systemy Odporne na Kryzys · ścieżka „Weryfikacja zagrożeń”**

Mieszkańcy zgłaszają zagrożenia (powódź, pożar, blackout, osoba potrzebująca pomocy) w aplikacji na
telefon. Zgłaszać mogą tylko osoby z **potwierdzoną tożsamością** (mObywatel, Profil Zaufany albo bank).
Osoby w pobliżu potwierdzają zgłoszenia albo im zaprzeczają, a moderator je weryfikuje. System osobno liczy
**wiarygodność** (czy to prawda), **priorytet** (jak groźne) i **ryzyko manipulacji** (farmy kont, trolle).
Mapa i ostrzeżenia są dla wszystkich. Działa też **bez internetu**: kolejka w telefonie, alerty z GPS,
zgłoszenia i ostrzeżenia **SMS-em**.

## Ta gałąź (`frontend-tarcza`) w repozytorium Hackathon_Wawa

- **Zmienia tylko** `Hackathon_Wawa.Client`: pusty szablon MAUI zastąpiony frontendem Tarcza (Blazor WebAssembly + PWA).
- **Dodaje** `Tarcza.Wspolne` (modele i logika frontendu), `Tarcza.slnx` i dokumentację.
- **Nie rusza** `Hackathon_Wawa` (API), `Hackathon_Wawa.Shared` (DTO), `Hackathon_Wawa.slnx` ani `.gitignore` –
  scalenie z `main` i z gałęzią backendu nie powinno dać konfliktów.

**Do ustalenia z backendem (ważne):** frontend mówi kontraktem z [KONTRAKT_API.md](KONTRAKT_API.md)
(`api/kategorie`, `api/zgloszenia`, `api/zgloszenia/{id}/oceny`, weryfikacja, moderacja, SMS…), a gałąź
`KacperBackEnd` ma na razie prostszy kontrakt z `Hackathon_Wawa.Shared/Dtos` (`api/categories`,
`api/reports`, `api/reports/{guid}/vote`). Do wyboru: API przechodzi na kontrakt z KONTRAKT_API.md
(modele z `Tarcza.Wspolne`), albo front dostaje warstwę tłumaczącą w `Services/ApiDaneService.cs`.
Do tego czasu front działa w trybie `Fake` (symulowany serwer w przeglądarce).

Wersje .NET: frontend i `Tarcza.Wspolne` są na **.NET 11**, API i `Hackathon_Wawa.Shared` na .NET 10 –
całość buduje .NET 11 SDK. `Hackathon_Wawa.slnx` wskazuje na nieistniejący `Hackathon_Wawa/Hackathon_Wawa.csproj`
(plik nazywa się `Hackathon_Wawa.Api.csproj`), dlatego wszystkie projekty są w `Tarcza.slnx`.

## Struktura

```
Tarcza.slnx                     ← otwórz to w Visual Studio (wszystkie 4 projekty)
├── Hackathon_Wawa/             ← API (backend) – bez zmian
├── Hackathon_Wawa.Shared/      ← DTO backendu – bez zmian
├── Hackathon_Wawa.Client/      ← frontend: Blazor WebAssembly + PWA (instalowana na telefonie)
│   ├── Pages/                  ← Mapa, Zglos, Szczegoly, Moje, Konto, Weryfikacja, Moderacja
│   ├── Layout/                 ← górna belka, dolny pasek zakładek (telefon), menu boczne (komputer)
│   ├── Shared/                 ← mapa, alert zbliżeniowy, okno SMS, bramka weryfikacji, panel demo…
│   ├── Services/               ← dane (Fake/Api), kolejka offline, alerty GPS, sesja, zdjęcia
│   └── wwwroot/                ← css, js (Leaflet, GPS, IndexedDB), service worker, manifest
├── Tarcza.Wspolne/             ← modele, adresy API, logika oceny, SMS, prywatność (do użycia też w API)
├── KONTRAKT_API.md             ← co ma zrobić backend (endpointy, JSON, reguły, SMS, login.gov.pl)
└── PRZEWODNIK.md               ← jak to działa + plan prezentacji i odpowiedzi dla jury
```

Przestrzenie nazw w kodzie frontendu: `Tarcza` (projekt `Hackathon_Wawa.Client`) i `Tarcza.Wspolne`.

## Uruchomienie

Potrzebny jest .NET 11 SDK.

```powershell
dotnet run --project Hackathon_Wawa.Client/Hackathon_Wawa.Client.csproj
```

Potem otwórz http://localhost:5074. W Visual Studio: otwórz `Tarcza.slnx`, projekt startowy `Hackathon_Wawa.Client`, profil `http`, F5.
Front i API naraz: prawy przycisk na rozwiązaniu → „Konfiguruj projekty startowe” → oba na „Uruchom”.
Wygląd aplikacji na telefon zobaczysz w przeglądarce: narzędzia deweloperskie (F12) → widok urządzenia
mobilnego. Na szerokim ekranie jest układ z menu bocznym.

## Dane testowe i prawdziwy backend

`Hackathon_Wawa.Client/wwwroot/appsettings.json`:

```json
{ "Dane": { "Tryb": "Fake", "AdresApi": "https://localhost:7118/" }, "Sms": { "NumerBramki": "" } }
```

- `"Fake"` – symulowany serwer w przeglądarce, bez backendu. **Odświeżenie strony przywraca dane
  startowe** (także „nowa_osoba” znów jest bez potwierdzonej tożsamości) – przydatne do powtórzenia pokazu.
  Kolejka wysyłki w telefonie (`localStorage`) zostaje.
- `"Api"` – front łączy się z backendem pod `AdresApi`. Instrukcja: **[KONTRAKT_API.md](KONTRAKT_API.md)**.
- `Sms:NumerBramki` – numer bramki SMS, gdy backend podłączy operatora. Do tego czasu puste (okno SMS
  pozwala wtedy skopiować treść, a w trybie demo „bramkę” symuluje przycisk).

## Scenariusz do prezentacji (blackout + ulewa w Warszawie), ok. 4 min

Panel **Tryb demo** jest w górnej belce (telefon) albo w menu bocznym (komputer).

1. **Mapa** – strefy w kolorze priorytetu (P1 czerwony … P4 zielony), styl obwódki = status
   (ciągła: potwierdzone/zweryfikowane, kreski: niezweryfikowane, kropki: sporne, rzadkie kropki:
   nieaktualne). Koło ratunkowe = punkt pomocy, ikona szpitala = obiekt krytyczny. „Brak zgłoszeń ≠ bezpiecznie”.
2. **Weryfikacja tożsamości** – Tryb demo → użytkownik *nowa_osoba* → zakładka **Zgłoś**: formularz jest
   zablokowany. **Potwierdź tożsamość** → *Aplikacja mObywatel* → **Potwierdź (demo)** → formularz się
   odblokowuje. (To neutralna symulacja; w prawdziwej wersji otwiera się login.gov.pl.)
3. **Zgłoszenie bez internetu** – Tryb demo → **Symuluj brak internetu**. Zgłoś *Podtopienie*, „Czy ktoś jest
   w zagrożeniu życia?” → **Tak**, zaznacz miejsce na mapie → **Zapisz w telefonie**. Od razu otwiera się okno
   **Wyślij zgłoszenie SMS-em** (kod mieści się w 1 SMS-ie) → **Demo: bramka odbiera SMS**. Potem
   **Przywróć internet** – kolejka dośle pełną wersję **bez duplikatu** (zakładka **Moje**).
4. **Alert zbliżeniowy** – Tryb demo → **Symuluj spacer w stronę zagrożenia**: telefon sam (z GPS, bez
   internetu) ostrzega „Uwaga: Podtopienie – 180 m przed Tobą”, a w strefie „Jesteś w strefie zagrożenia”.
5. **Alerty SMS** – zakładka **Konto** → numer telefonu (kod demo pokazuje się na ekranie) → **Wysyłaj mi
   alerty SMS** → punkt na mapie, promień 5 km → **Zapisz**. Ikona telefonu na dole pokazuje SMS-y wysłane
   przez bramkę: tylko potwierdzone P1–P2, bez linków, bez powtórzeń.
6. **Troll i farma kont** – zdarzenie „PALI SIĘ PAŁAC KULTURY!!!” (Plac Defilad): 5 kont założonych wczoraj
   potwierdza je w kilka minut, dwie zaufane osoby zaprzeczają. Wynik: priorytet P1, ale **wiarygodność
   9/100**, status **Sporne**, **ryzyko manipulacji: Wysokie** („nowe konta razem najwyżej +35 pkt”).
   Zdarzenie nie znika – decyduje moderator.
7. **Moderator** – Tryb demo → *Moderator* → zakładka **Moderacja** (kolejka „do weryfikacji”, ryzyko,
   nadużycia, konta z kolumną tożsamości, dziennik zmian, log SMS). W karcie zdarzenia: **Fałszywe** →
   troll traci punkty, trafnie głosujący zyskują. Każda decyzja trafia do dziennika.

## Jak liczona jest ocena (`Tarcza.Wspolne/Logika/OcenaZgloszen.cs`)

- **Priorytet** = waga kategorii × zasięg (×1 … ×2,5) × obiekt krytyczny (×1 … ×2) × trend (×0,8 … ×2)
  \+ czas oczekiwania (0,25 pkt/h, maks. 2). Progi: **P1 ≥ 15**, **P2 ≥ 8**, **P3 ≥ 4**, niżej P4.
  Priorytet **nie** zależy od wiarygodności – obie oceny łączymy w komunikat („mocne ostrzeżenie”,
  „możliwe zagrożenie – do weryfikacji” …).
  Przykłady: zalany DPS 8 × 1,3 × 1,5 × 1,3 = **20,28 → P1**; blackout osiedla 4 × 1,7 = **6,8 → P3**;
  blackout przy szpitalu 4 × 1,7 × 1,5 = **10,2 → P2**.
- **Wiarygodność** 0–100 (punktacja, nie prawdopodobieństwo): rośnie z niezależnymi źródłami (każda osoba
  liczy się raz), spada z zaprzeczeniami i czasem. Nowe konta (< 7 dni) razem najwyżej +35 pkt.
  Waga głosu 0,1–0,6 zależnie od punktów (0–100), ×0,7 bez potwierdzonego telefonu, ×0,3 dla konta-ducha;
  moderator 0,9.
- **Statusy**: UNVERIFIED → CORROBORATED (pewność ≥ 70 i ≥ 2 źródła) → VERIFIED (tylko moderator);
  DISPUTED (dużo zaprzeczeń – nie usuwamy); STALE (brak nowych informacji ≠ rozwiązane); RESOLVED; FALSE_REPORT.
- **Punkty** po pierwszej decyzji moderatora: +5 prawdziwe zgłoszenie, −10 fałszywe, +1 trafny głos, −2 nietrafny.

## Offline i klęski żywiołowe

- **Kolejka w telefonie** z priorytetami (T0 zagrożenie życia … T3 zdjęcia) i `IdLokalne` – ponowienie
  nie robi duplikatu. Zdjęcia czekają w IndexedDB i nie blokują tekstu.
- **SMS w obie strony**: zgłoszenie jako kod w jednym SMS-ie (gdy nie ma internetu, ale jest zasięg) oraz
  ostrzeżenia SMS od bramki dla osób z włączonymi alertami.
- **Alerty zbliżeniowe** z GPS na zapisanych strefach – działają bez internetu (wibracja, dźwięk, powiadomienie).
- Ostatnie dane z godziną („Dane z 19:53”) i ostrzeżeniem, że mogły pojawić się nowe zagrożenia.
- Service worker zapisuje aplikację i kafelki mapy, które już oglądałeś. **W trybie deweloperskim
  (`dotnet run`) service worker nic nie zapisuje** – prawdziwe offline działa po publikacji:
  ```powershell
  dotnet publish Hackathon_Wawa.Client/Hackathon_Wawa.Client.csproj -c Release
  ```

## Uczciwie: czego jeszcze nie ma

- Wysyłanie SMS-ów i potwierdzanie tożsamości są w trybie demo **symulowane**. Prawdziwa bramka SMS
  (operator) i login.gov.pl (porozumienie z Ministerstwem Cyfryzacji) to praca backendu i formalności.
- GPS, powiadomienia i service worker wymagają **https** – na prawdziwym telefonie potrzebny jest hosting
  z https albo tunel.
- SMS nie dojdzie, gdy padnie stacja bazowa – wtedy zostaje 112 i komunikaty służb (Alert RCB).
- Mapy offline: zapisują się tylko oglądane kafelki; pobieranie całego miasta to kolejny krok
  (z własnego serwera kafelków, nie z OpenStreetMap).
