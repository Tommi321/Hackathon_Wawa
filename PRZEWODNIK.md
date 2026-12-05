# Przewodnik po Tarczy (wersja 2: aplikacja na telefon)

> Do nauki przed hackathonem. Najpierw sekcje 1, 9 i 10 (to, co powiecie jury), potem reszta.
> W Visual Studio podgląd Markdown włączysz przyciskiem „Podgląd” nad plikiem.
> **W repozytorium Hackathon_Wawa (gałąź frontend-tarcza):** frontend `Tarcza` leży w folderze `Hackathon_Wawa.Client`,
> wspólne modele w `Tarcza.Wspolne`. Rozwiązanie do otwarcia: `Tarcza.slnx`.

---

## 1. Tarcza w 30 sekund (do powiedzenia jury)

W kryzysie (powódź, blackout) ludzie zgłaszają zagrożenia, ale robi się chaos: plotki, trolle, farmy kont
i dziesięć zgłoszeń tej samej rzeczy. **Tarcza to społeczna mapa zagrożeń na telefon.**
Zgłaszać może tylko osoba z **potwierdzoną tożsamością** (mObywatel, Profil Zaufany albo bank), więc jedna
osoba = jedno konto. Sąsiedzi potwierdzają albo zaprzeczają, a moderator weryfikuje. System osobno liczy
**wiarygodność** (czy to prawda), **priorytet** (jak groźne) i **ryzyko manipulacji**, zawsze z jawnym
uzasadnieniem. Mapa i ostrzeżenia są dla wszystkich – także bez internetu: telefon sam ostrzega z GPS,
zgłoszenie czeka w kolejce albo idzie **SMS-em**, a bramka wysyła **ostrzeżenia SMS** potwierdzonych zagrożeń.

---

## 2. Architektura w jednym obrazku

```
 Telefon (Blazor WebAssembly + PWA)                         Backend (koledzy, C# + baza)
 ┌──────────────────────────────────────────┐              ┌─────────────────────────────┐
 │ Strony (Mapa, Zgłoś, Szczegóły, Konto…)  │              │ Minimal API + EF Core        │
 │        │ znają tylko IDaneService        │   HTTP/JSON  │ te same klasy i logika       │
 │   FakeDaneService  ←→  ApiDaneService ───┼─────────────►│ z Tarcza.Wspolne             │
 │   (symulowany serwer)  (prawdziwe API)   │              │ login.gov.pl, bramka SMS     │
 │ KolejkaOffline · Alerty (GPS) · Sesja    │◄── SMS ──────┤ (ostrzeżenia), webhook SMS   │
 │ tarcza.js: Leaflet, GPS, IndexedDB       │── SMS ──────►│ (zgłoszenia bez internetu)   │
 └──────────────────────────────────────────┘              └─────────────────────────────┘
               Tarcza.Wspolne: modele, KontraktApi, OcenaZgloszen, Prywatnosc, Sms, Geo
```

Klucz: **jedna logika w C#** (`Tarcza.Wspolne`) dla telefonu i serwera. Serwer liczy ocenę „na serio”,
telefon offline liczy ten sam wzór jako szacunek „tymczasowy”.

---

## 3. Pliki – jedno zdanie na plik

### `Tarcza.Wspolne` (wspólne dla frontu i backendu)
| Plik | Co robi |
|---|---|
| `Modele/Enumy.cs` | role, statusy kont i zdarzeń (`UNVERIFIED`…`FALSE_REPORT`), skala, wpływ, trend, źródło (aplikacja/SMS), media, nadużycia, metoda weryfikacji tożsamości |
| `Modele/Uzytkownik.cs` | konto (punkty 0–100, telefon, **tożsamość potwierdzona**), własne konto z alertami SMS i DTO weryfikacji |
| `Modele/Kategoria.cs` | 13 kategorii z wagą bazową, czasem ważności, promieniem strefy, „wrażliwa”, „punkt pomocy”, **numer służby** (np. 991); obiekty krytyczne |
| `Modele/Zgloszenie.cs` | zagregowane zdarzenie + `Obserwacja`, `Ocena`, `Media`, DTO wysyłane przez front, moderacja, audyt, SMS |
| `Modele/WynikOceny.cs` | wynik liczony przez serwer: pewność, ryzyko, priorytet ze składnikami i uzasadnieniem |
| `KontraktApi.cs` | adresy wszystkich endpointów w jednym miejscu (front i backend) |
| `Logika/OcenaZgloszen.cs` | ★ serce: wagi głosów, kto może zgłaszać, statusy, pewność, ryzyko, priorytet, punkty, agregacja |
| `Logika/Prywatnosc.cs` | maskowanie przed wysłaniem: cudze nicki i ID, kratka 200 m dla kategorii wrażliwych |
| `Logika/Sms.cs` | kiedy wysłać ostrzeżenie SMS i jego treść; kod zgłoszenia SMS-em i parser dla bramki |
| `Logika/Geo.cs` | odległość i kierunek między punktami (wzór haversine) |

### `Hackathon_Wawa.Client/Services`
| Plik | Co robi |
|---|---|
| `IDaneService.cs` | umowa: jakie operacje na danych istnieją (strony nie wiedzą, czy to Fake, czy Api) |
| `FakeDaneService.cs` | **symulowany serwer** z wszystkimi regułami backendu i scenariuszem „blackout + ulewa” – żywa specyfikacja |
| `ApiDaneService.cs` | to samo przez HTTP: nagłówki, delta sync, cache, zamiana kodów HTTP na wyjątki |
| `KolejkaOfflineService.cs` | kolejka wysyłki w telefonie: priorytety T0–T3, statusy, ponowienia, idempotencja, znacznik „wysłano SMS-em” |
| `AlertyService.cs` | alerty zbliżeniowe z GPS (progi 500/300/150 m, kierunek ruchu, bez powtórzeń) + symulowany spacer |
| `Ocenianie.cs` | pobiera zdarzenia i dolicza ocenę tymczasową offline (mapa odświeża dane co 30 s) |
| `SesjaService.cs` | kto jest zalogowany (demo: lista), `MozeZglaszac` |
| `Tozsamosc.cs`, `PamiecLokalna.cs`, `MediaLokalne.cs`, `PowiadomieniaService.cs` | id/token użytkownika, `localStorage`, zdjęcia w IndexedDB, dymki z komunikatami |

### `Hackathon_Wawa.Client/Pages` i `Hackathon_Wawa.Client/Shared`
| Plik | Co robi |
|---|---|
| `Mapa.razor` (`/`) | mapa stref, filtry, legenda, „najbliższe i najważniejsze”, punkty pomocy, włączanie GPS |
| `Zglos.razor` (`/zglos`) | formularz (bramka tożsamości, 13 kategorii, 112, karta „Zgłoś też: 991/992/994/986”, zasięg, opis, zdjęcia, GPS, duplikaty, offline + SMS) |
| `Szczegoly.razor` (`/zgloszenia/{id}`) | karta zdarzenia: status, głosy, obserwacje, zdjęcia, wiarygodność, ryzyko, wzór priorytetu, panel moderatora |
| `Moje.razor`, `Konto.razor` | kolejka wysyłki i własne zgłoszenia; tożsamość, telefon, alerty SMS, powiadomienia, prywatność |
| `Weryfikacja.razor` (`/weryfikacja`) | wybór metody → (demo) ekran symulacji / (Api) przekierowanie na login.gov.pl |
| `Moderacja.razor` | zakładki: do weryfikacji, ryzyko, nadużycia, konta (z tożsamością), dziennik, log SMS |
| `Layout/*` | górna belka + **dolny pasek zakładek** na telefonie, menu boczne na komputerze |
| `Shared/*` | mapa, wybór miejsca, baner alertu, okno SMS, telefon z SMS-ami (demo), bramka weryfikacji, panel demo, plakietki, galeria… |
| `wwwroot/js/tarcza.js` | Leaflet, GPS, alarm (wibracja, dźwięk, powiadomienie), zdjęcia (kompresja, usuwanie EXIF), schowek, SMS |
| `wwwroot/service-worker*.js` | offline aplikacji i kafelków, kliknięcie powiadomienia, push z serwera |

---

## 4. Najważniejsze przepływy

**Start aplikacji:** `MainLayout` → `Sesja` (kto to), `Kolejka` (co czeka w telefonie, czy jest sieć),
`Alerty` (historia alertów) → strona pobiera zdarzenia przez `Ocenianie` → mapa.

**Potwierdzenie tożsamości (jednorazowo, online):** Zgłoś → bramka → `/weryfikacja` → metoda →
`PotwierdzTozsamoscAsync` → (demo) od razu `TozsamoscPotwierdzona = true` / (Api) login.gov.pl i powrót →
`Sesja.OdswiezAsync()` → formularz odblokowany. Serwer sprawdza to samo przy każdym zgłoszeniu i głosie.

**Zgłoszenie:** formularz → `Kolejka.ZapiszZgloszenieAsync` (zapis w telefonie z `IdLokalne`) → próba
wysyłki → serwer: idempotencja → „czy to już było SMS-em” → agregacja w 200 m → nowe zdarzenie → przeliczenie
→ ewentualne SMS-y do innych → odpowiedź → karta zdarzenia.

**Bez internetu:** to samo, ale operacja zostaje „Zapisana w telefonie”; przy zagrożeniu życia od razu
otwiera się **okno SMS** z kodem (`Sms.KodZgloszenia`). Bramka (webhook) dodaje zdarzenie, a gdy wróci sieć,
kolejka dośle pełną wersję – serwer połączy ją po skrócie `IdLokalne`, więc nie ma duplikatu.

**Alert zbliżeniowy:** GPS (`tarcza.gps`) → `AlertyService` liczy odległość do krawędzi stref i kierunek
ruchu → baner + wibracja + dźwięk (+ powiadomienie, gdy aplikacja w tle). Działa na zapisanych strefach, bez
internetu. Ten sam alert nie powtarza się, chyba że zagrożenie stanie się poważniejsze.

**Ostrzeżenie SMS:** po każdej zmianie zdarzenia serwer sprawdza `Sms.CzyWyslacOstrzezenie`
(potwierdzone/zweryfikowane P1–P2, nie wrażliwe) → konta z alertami, których obszar styka się ze strefą →
SMS bez linków, ≤ 160 znaków, bez powtórzeń.

---

## 5. Jak liczymy (sekcja do nauki na pamięć)

**Waga głosu** = `0,1 + 0,5 × punkty/100`, potem ×0,7 bez potwierdzonego telefonu, ×0,3 konto-duch
(90+ dni bez aktywności). Moderator 0,9, zablokowany 0.
- Ania_K (82 pkt, telefon): **0,51** · Michal_W: **0,42** · nowe konto bez telefonu (50 pkt): 0,35 × 0,7 ≈ **0,25**.

**Siła źródeł** = `1 − Π(1 − waga)`, każda osoba liczy się raz. **Nowe konta (< 7 dni) liczone razem i
przycięte do 0,35** – farma kont nie przebije się sama.

**Wiarygodność 0–100** = `100 × siła potwierdzeń × (1 − siła zaprzeczeń) × aktualność × jakość GPS × zgodność
czasu`. To punktacja, a nie prawdopodobieństwo. Moderator „zweryfikowane” = 100, „fałszywe” = 0.

**Statusy:** decyzja moderatora wygrywa → minął czas ważności = **STALE** (≠ rozwiązane) → siła zaprzeczeń
≥ 0,6 = **DISPUTED** (zostaje na mapie) → wiarygodność ≥ 70 i ≥ 2 źródła (w tym nie tylko nowe konta) =
**CORROBORATED** → inaczej **UNVERIFIED**. Głosy nigdy nie dają **VERIFIED**.

**Ryzyko manipulacji** (osobno, nie zmienia priorytetu): punkty za przewagę nowych kont, wysyp 5 głosów
w 5 minut, silne głosy za i przeciw naraz, autor o niskiej wadze, podejrzany czas z telefonu → Niskie / Średnie / Wysokie.

**Priorytet** = `waga kategorii × zasięg × obiekt krytyczny × trend + oczekiwanie` → P1 ≥ 15, P2 ≥ 8, P3 ≥ 4.
- zasięg ×1 / 1,3 / 1,7 / 2 / 2,5 · obiekt ×1 / 1,3 (sama bliskość, 300 m) / 1,5 / 2 · trend ×0,8 / 1 / 1,3 / 1,5 / 2 ·
  oczekiwanie 0,25 pkt/h, maks. 2 (P1 tylko z oczekiwania jest oznaczone do ponownej oceny).
- Zalany DPS: 8 × 1,3 × 1,5 × 1,3 = **20,28 → P1**, wiarygodność wysoka → „mocne ostrzeżenie”.
- Blackout osiedla: 4 × 1,7 = **6,8 → P3**. Blackout przy szpitalu: 4 × 1,7 × 1,5 = **10,2 → P2**.
- Troll „PALI SIĘ PAŁAC KULTURY!!!”: 10 × 2,5 = **25 → P1**, ale: 6 nowych kont razem ≤ 0,35; zaprzeczają
  Ania i Michał → siła zaprzeczeń 1 − 0,49 × 0,58 = **0,72** → **Sporne**; wiarygodność ≈ 0,35 × 0,28 × 0,95 ≈ **9/100**;
  ryzyko **Wysokie**. Na ekranie: „Możliwe zagrożenie – niepotwierdzone” → decyzja dla moderatora.

**Punkty** (tylko przy pierwszej decyzji moderatora): +5 prawdziwe zgłoszenie, −10 fałszywe, +1 trafny głos,
−2 nietrafny, zakres 0–100, start 50. **Odległości:** duplikat/agregacja 200 m, obiekt krytyczny 300 m,
kratka prywatności 200 m.

---

## 6. Tożsamość – jak to wygląda naprawdę

- **login.gov.pl (Węzeł Krajowy)** daje logowanie przez mObywatel, Profil Zaufany i banki. Potrzebne
  porozumienie z Ministerstwem Cyfryzacji; komercyjnie – brokerzy tożsamości bankowej (np. mojeID).
- Zapisujemy **tylko**: „potwierdzono”, metodę, datę i skrót HMAC z PESEL (żeby ta sama osoba nie założyła
  drugiego konta). **Nie** zapisujemy imienia, nazwiska ani PESEL. Tarcza nie widzi hasła.
- Na demo: neutralna symulacja („Potwierdź (demo)”), bez logotypów i bez udawania prawdziwych stron logowania.
- Kto jest zablokowany bez weryfikacji: zgłaszanie, głosowanie, zdjęcia, zgłaszanie nadużyć.
  Kto ma wszystko bez weryfikacji: mapa, alerty zbliżeniowe, alerty SMS, przycisk 112.

---

## 7. Słowniczek

| Pojęcie | Wyjaśnienie w 1–2 zdaniach |
|---|---|
| **Blazor WebAssembly** | C# działający w przeglądarce. Po pobraniu działa bez serwera – kluczowe offline. |
| **PWA** | Strona instalowana na telefonie jak aplikacja (ikona, pełny ekran), działa offline dzięki service workerowi. Bez sklepu. |
| **Service worker** | Skrypt w tle przeglądarki: podaje pliki z cache, odbiera push, obsługuje kliknięcie powiadomienia. |
| **localStorage / IndexedDB** | Pamięć w przeglądarce, która zostaje po zamknięciu. Kolejka i dane / zdjęcia czekające na wysyłkę. |
| **Idempotencja** | Wysłanie tego samego dwa razy daje ten sam efekt co raz. U nas `IdLokalne` (Guid z telefonu). |
| **Agregacja** | Zgłoszenia tej samej kategorii w 200 m to jedno zdarzenie z wieloma obserwacjami (oryginały zostają). |
| **Delta sync** | Telefon pobiera tylko zdarzenia zmienione od ostatniego razu (`?zmienioneOd=`). Oszczędza słaby zasięg. |
| **GSM-7** | Alfabet SMS-a bez polskich liter – wtedy mieści się 160 znaków w jednym SMS-ie. |
| **Webhook** | Adres, pod który operator SMS sam wysyła przychodzące wiadomości. |
| **Węzeł Krajowy / login.gov.pl** | Państwowy system logowania (mObywatel, Profil Zaufany, banki). |
| **HMAC** | Skrót z tajnym kluczem: pozwala sprawdzić „ta sama osoba?”, nie przechowując PESEL. |
| **Farma kont / atak Sybil** | Wiele fałszywych kont jednej osoby. Bronimy się weryfikacją tożsamości, limitem nowych kont i ryzykiem. |
| **Słup** | Prawdziwa osoba, która „pożycza” swoją tożsamość. Weryfikacja go nie zatrzyma – dlatego zostają limit i ryzyko. |
| **Komponent / `@inject` / `[Parameter]`** | Plik `.razor` (HTML + C#) / wstrzyknięcie serwisu / wejście komponentu. |
| **`StateHasChanged()`** | „Przerysuj mnie” – gdy zmiana przyszła spoza kliknięcia (timer, GPS, inny serwis). |
| **JS interop** | C# woła JavaScript (`IJSRuntime`), JavaScript woła C# (`[JSInvokable]`). |
| **UTC** | Czas uniwersalny. Zapisujemy w UTC, pokazujemy lokalnie; czas serwera, nie telefonu. |

---

## 8. Plan prezentacji (3–5 min)

1. **Problem (30 s):** „W powodzi 112 jest przeciążone, a w grupach krążą plotki. Kto ma wiedzieć, któremu
   zgłoszeniu wierzyć i gdzie jest naprawdę groźnie – zwłaszcza gdy nie ma internetu?”
2. **Rozwiązanie (20 s):** zdanie z sekcji 1.
3. **Demo na telefonie (2,5 min)** – scenariusz z README: weryfikacja nowej osoby → zgłoszenie bez internetu
   + SMS → spacer i alert → troll i farma kont (Sporne, ryzyko Wysokie) → moderator.
4. **Jak weryfikujemy (40 s):** trzy osobne oceny + jawne uzasadnienie (pokażcie wzór priorytetu na karcie).
5. **Technologia (20 s):** Blazor WASM + PWA, wspólna biblioteka C# dla telefonu i serwera, SMS w obie strony.
6. **Co dalej (20 s):** sekcja 11.

---

## 9. Checklista przed wyjściem na scenę

- [ ] Aplikacja uruchomiona **wcześniej** i otwarta (pierwsze ładowanie trwa kilka sekund).
- [ ] Widok telefonu: F12 → tryb urządzenia (np. 390 × 844) albo prawdziwy telefon (wymaga https – sekcja 12).
- [ ] **Nie odświeżajcie strony w trakcie** – w trybie Fake dane wracają do startu (przed pokazem to zaleta:
      odświeżenie przywraca „nowa_osoba” bez weryfikacji).
- [ ] Przed pokazem wyczyśćcie dane strony (F12 → Application → Storage → Clear site data) albo okno
      prywatne – kolejka, wybrany użytkownik i historia alertów są zapamiętane.
- [ ] „Symuluj spacer” sam czyści historię alertów, więc alert pojawi się przy każdej próbie.
- [ ] **Plan B:** backend padł → `"Tryb": "Fake"` w `appsettings.json`. Demo działa bez serwera.
- [ ] Nagrany krótki film z demo na wypadek problemów z rzutnikiem.

---

## 10. Pytania jury i gotowe odpowiedzi

**„Po co weryfikacja tożsamości? Nie odstraszy ludzi?”**
Zgłaszanie bez weryfikacji to zaproszenie dla trolli i farm kont – w kryzysie jedna fałszywka potrafi wywołać
panikę. Weryfikacja jest **jednorazowa** i robi się ją wcześniej (jak włączenie alertów), a mapa, alerty
i 112 są dla każdego. Nie przechowujemy danych osobowych – tylko znacznik i skrót.

**„A co, jeśli ktoś przyjdzie z prawdziwą tożsamością i będzie kłamał?”**
Wtedy działa reszta systemu: nowe konta razem dają najwyżej +35 pkt, zaprzeczenia zaufanych osób zmieniają
status na „Sporne”, ryzyko manipulacji podnosi flagę, moderator decyduje, a za fałszywkę jest −10 pkt (za prawdę
tylko +5). Pokazujemy to na żywo na przykładzie trolla i 5 kont-„słupów”.

**„Dlaczego zgłoszenie z wiarygodnością 9/100 jest na liście P1?”**
Priorytet i wiarygodność to dwie osobne osie. Zgłoszenie o czymś groźnym **nie może zniknąć**, bo koszt
przeoczenia prawdziwego jest większy niż koszt sprawdzenia fałszywego. Mieszkaniec widzi „Możliwe zagrożenie –
niepotwierdzone”, a moderator ma je na górze kolejki.

**„Co, jeśli nie ma internetu?”**
Telefon i tak ostrzega (GPS + zapisane strefy). Zgłoszenie czeka w kolejce i wyśle się samo; pilne idzie od razu
SMS-em (jeden SMS, kod czytany przez bramkę). Osoby z alertami SMS dostają ostrzeżenia bez internetu. Mapa
pokazuje, z której godziny są dane, i mówi wprost: „Brak zgłoszeń ≠ bezpiecznie”.

**„A gdy nie ma też sieci komórkowej?”**
Wtedy żadna aplikacja nie pomoże – zostaje 112 (z innej sieci / telefonu), syreny i komunikaty służb. Mówimy to
w aplikacji i nie udajemy, że Tarcza je zastępuje.

**„Czemu nie wysyłacie zgłoszeń awarii prądu prosto do Tauronu / operatora?”**
Bo operatorów jest kilku (Tauron, PGE, Enea, Energa, Stoen w Warszawie) i nie mają wspólnego, publicznego API
do przyjmowania zgłoszeń. Dlatego po wybraniu kategorii pokazujemy kartę „Zgłoś też” z jednym przyciskiem:
991 (pogotowie energetyczne łączy z operatorem z danego terenu), 992 gaz, 994 woda, 986 straż miejska, 112 przy
pożarze i zagrożeniu życia. Telefon dzwoni też bez internetu. Tarcza pokazuje zasięg awarii innym, a oficjalny
kanał zostaje oficjalny. Numery są w tabeli `Kategoria`, więc da się je zmienić bez kodu.
Na roadmapie: porównywanie zgłoszeń z komunikatami operatorów o wyłączeniach („potwierdzone przez operatora”).

**„Duplikaty?”**
Formularz proponuje „potwierdź istniejące” w promieniu 200 m, a serwer i tak łączy je w jedno zdarzenie
z obserwacjami. Liczba zgłoszeń ≠ liczba świadków – każda osoba liczy się raz.

**„Czarna skrzynka?”**
Nie: jawny wzór i uzasadnienie na każdej karcie („Pożar: waga 10, zasięg ×2,5…”), wersja konfiguracji i czas
obliczenia. Wagi kategorii są w bazie – można je dostroić pod konkretny kryzys.

**„Prywatność / RODO?”**
Inni widzą „Mieszkaniec”, nie nick ani ID. Osoba potrzebująca pomocy jest pokazywana tylko jako obszar ~200 m,
bez opisu i zdjęć, i nigdy w SMS-ach. Zdjęcia tracą metadane (GPS z aparatu) już w telefonie. Obszar alertów
wybiera użytkownik – nie śledzimy, gdzie jest. Z tożsamości trzymamy tylko znacznik i skrót.

**„Dlaczego SMS bez linków?”**
Link w SMS-ie „od Tarczy” to idealny wzór dla oszustów (phishing). Nasze SMS-y mówią tylko, co i gdzie, i że
nie zastępują 112.

**„Dlaczego Blazor i PWA, a nie aplikacja ze sklepu?”**
Instalacja z przeglądarki w sekundę (ważne w kryzysie), działa offline, a cały zespół pisze w C# – logika
oceny to jeden plik dla telefonu i serwera.

**„Czy to się skaluje?”**
Front to pliki statyczne (CDN). Delta sync zmniejsza ruch. API jest bezstanowe, w bazie indeksy na `IdLokalne`
i parze (zdarzenie, użytkownik). SMS-y wysyła bramka operatora, nie nasz serwer.

---

## 11. Słabe strony – mówcie o nich pierwsi

- **Weryfikacja tożsamości i SMS-y są symulowane** w demo. Prawdziwe: login.gov.pl (porozumienie z
  ministerstwem) i operator SMS – to backend i formalności, a kontrakt jest już opisany.
- **https:** GPS, powiadomienia i offline na prawdziwym telefonie wymagają hostingu z https.
- **Mapy offline:** tylko kafelki już oglądane; pobieranie całego obszaru to następny krok (własny serwer kafelków).
- **Push przy zamkniętej aplikacji:** service worker jest gotowy, brakuje subskrypcji i wysyłki po stronie serwera.
- **Dane testowe** są przykładowe, współrzędne obiektów przybliżone.

### Co dalej (roadmapa na slajd)
1. Podłączenie login.gov.pl i operatora SMS (kontrakt gotowy).
2. Web Push dla zamkniętej aplikacji i mapy offline całej gminy.
3. Integracja ze służbami: eksport dla PSP / centrum powiadamiania, widok dla gminy; komunikaty operatorów
   sieci o wyłączeniach prądu jako źródło „potwierdzone przez operatora”.
4. Komunikaty w kilku językach (PL/UA/EN) i tryb dla seniorów (duże przyciski, czytnik ekranu).
5. Podpowiedź kategorii z opisu i łączenie duplikatów między kategoriami.

---

## 12. Pokaz na prawdziwym telefonie (opcjonalnie)

GPS, powiadomienia i service worker działają tylko na `https` (albo `localhost`). Żeby pokazać na telefonie:
opublikujcie aplikację (`dotnet publish Hackathon_Wawa.Client/Hackathon_Wawa.Client.csproj -c Release`) na hostingu z https albo użyjcie
tunelu z https do komputera. Publikacja w internecie oznacza, że strona jest publiczna – zdecydujcie o tym
świadomie (dane są testowe, ale adres może się rozejść).

---

## 13. Kto co mówi (propozycja)

- **Frontend (Ty):** demo na telefonie, mapa, offline + SMS, alerty, weryfikacja tożsamości (ekran).
- **Backend:** API, baza, reguły (tożsamość na serwerze, idempotencja, agregacja, punkty, audyt), bramka SMS, login.gov.pl.
- **Wszyscy:** wzory z sekcji 5 – o to jury zapyta na pewno.
