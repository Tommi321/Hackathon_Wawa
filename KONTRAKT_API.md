# Kontrakt API – Tarcza (wersja 2)

Dokument dla backendu (C# + baza danych). Frontend (Blazor WebAssembly, aplikacja na telefon / PWA)
działa już na danych testowych (`FakeDaneService`). Żeby przełączyć go na prawdziwe API, backend wystawia
endpointy opisane niżej, a we froncie zmienia się jedną linijkę w `Hackathon_Wawa.Client/wwwroot/appsettings.json`.

> **Najważniejsza zasada:** `Hackathon_Wawa.Client/Services/FakeDaneService.cs` to **działająca specyfikacja**.
> Każda reguła z tego dokumentu jest tam zaprogramowana – backend przepisuje ją na EF Core / SQL
> i woła **te same metody** z `Tarcza.Wspolne/Logika` (ocena, statusy, SMS, prywatność).

---

## 0. Co się zmieniło względem wersji 1

| Było | Jest |
|---|---|
| Rola `Sztab` | `Moderator` (weryfikuje treści, to **nie** jest sztab kryzysowy) |
| Statusy `Aktywne/Potwierdzone/Odrzucone/Wygasle` | statusy ze specyfikacji: `UNVERIFIED`, `CORROBORATED`, `VERIFIED`, `DISPUTED`, `STALE`, `RESOLVED`, `FALSE_REPORT` |
| `PUT api/zgloszenia/{id}/status` | `PUT api/zgloszenia/{id}/moderacja` (decyzja + skala / wpływ / trend + moderacja zdjęć) |
| Jedna ocena na osobę, na zawsze | jeden **aktywny** głos na osobę – nowy zastępuje poprzedni |
| Każde zgłoszenie = osobny rekord | **agregacja**: zgłoszenie w promieniu 200 m tej samej kategorii → `Obserwacja` istniejącego zdarzenia |
| Front liczył pewność i priorytet | **serwer** liczy `WynikOceny` i odsyła go w `Zgloszenie.Wynik` |
| Brak | potwierdzenie **tożsamości** (login.gov.pl), telefon + **alerty SMS**, **zgłoszenia SMS-em**, zdjęcia/filmy, nadużycia, audyt, delta sync, maskowanie danych |
| Brak | `Kategoria.numerSluzby` / `nazwaSluzby` / `wskazowkaSluzby` (opcjonalne) – karta „Zgłoś też: …” z przyciskiem „Zadzwoń”, np. awaria prądu → 991 |

---

## 1. Jak podłączyć backend w 5 krokach

1. **Projekt Web API jest już w repozytorium**: `Hackathon_Wawa/Hackathon_Wawa.Api.csproj`. Żeby używał
   tych samych modeli co front (wymaga .NET 11 w API, bo `Tarcza.Wspolne` jest na .NET 11):
   ```powershell
   dotnet add Hackathon_Wawa/Hackathon_Wawa.Api.csproj reference Tarcza.Wspolne/Tarcza.Wspolne.csproj
   ```
   Uwaga: gałąź `KacperBackEnd` ma na razie inny, prostszy kontrakt (`Hackathon_Wawa.Shared/Dtos`,
   `api/reports`) – patrz sekcja „Do ustalenia z backendem” w README.
2. **Używaj klas z `Tarcza.Wspolne`**, nie twórz własnych DTO – wtedy JSON zgadza się co do litery:
   - `Modele/` – encje (`Uzytkownik`, `Kategoria`, `ObiektKrytyczny`, `Zgloszenie`, `Obserwacja`, `Ocena`, `Media`, …), enumy i DTO,
   - `KontraktApi.cs` – adresy endpointów (`KontraktApi.ZgloszenieWzor` itd., już z `{id:int}`),
   - `Logika/OcenaZgloszen.cs` – wagi głosów, statusy, priorytet, punkty, wygasanie, agregacja,
   - `Logika/Prywatnosc.cs` – maskowanie danych przed wysłaniem do klienta,
   - `Logika/Sms.cs` – treść ostrzeżeń SMS i parser zgłoszeń SMS-em.
3. **CORS** (front i API na różnych portach):
   ```csharp
   builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
       .WithOrigins("http://localhost:5074", "https://localhost:7234")
       .AllowAnyHeader().AllowAnyMethod()));
   app.UseCors();
   ```
4. **Port API** w tym repozytorium: `https://localhost:7118` (http: `5170`) – `Hackathon_Wawa/Properties/launchSettings.json`.
   Front działa na `http://localhost:5074` / `https://localhost:7234`.
5. **Przełącz front** w `Hackathon_Wawa.Client/wwwroot/appsettings.json`:
   ```json
   { "Dane": { "Tryb": "Api", "AdresApi": "https://localhost:7118/" }, "Sms": { "NumerBramki": "" } }
   ```
   `"Tryb": "Fake"` wraca do danych testowych bez backendu. `Sms:NumerBramki` wpisujecie dopiero, gdy
   będzie prawdziwy numer bramki SMS od operatora (do tego czasu zostaw puste).

---

## 2. Format, nagłówki, błędy

- **camelCase** (domyślne w ASP.NET Core): `kategoriaId`, `punktyWiarygodnosci`.
- **Enumy jako tekst** – atrybuty `[JsonConverter]` są już na enumach. Statusy zdarzeń mają nazwy ze
  specyfikacji: `"status": "CORROBORATED"`. Pozostałe enumy – nazwy z C#: `"skala": "Lokalna"`.
- **Daty zawsze UTC z `Z`**: `"2026-12-05T12:42:00Z"`. EF Core z SQL Server zwraca `Kind = Unspecified` –
  użyj konwertera z sekcji 10, inaczej front przesunie godziny.
- **Kto pyta**: na hackathon front wysyła nagłówek `X-Demo-Uzytkownik: <id>` (wybór w „Tryb demo”),
  a gdy jest token – także `Authorization: Bearer <token>`. Docelowo tożsamość bierzecie **z tokena**;
  pola `autorId` / `uzytkownikId` w body traktujcie tylko jako kontrolę zgodności.
- **Błędy** (front pokazuje tekst użytkownikowi, więc pisz po polsku, zwykłym tekstem):

  | Kod | Kiedy | Co robi front |
  |---|---|---|
  | `400` / `409` | reguła biznesowa („To zdarzenie jest już zamknięte.”) | pokazuje tekst, operacja w kolejce = **Odrzucona** (bez ponawiania) |
  | `401` / `403` | brak uprawnień, **brak potwierdzonej tożsamości**, konto zablokowane | pokazuje tekst (albo „Brak uprawnień”), **Odrzucona** |
  | `404` | brak zdarzenia | „Nie ma takiego zdarzenia” |
  | `5xx`, timeout, brak sieci | awaria | kolejka **ponawia** (5 s, 10 s, 20 s … do 5 min) |

---

## 3. Endpointy

| Metoda | Adres | Body | Zwraca | Kto |
|---|---|---|---|---|
| GET | `api/kategorie` | – | `Kategoria[]` | wszyscy |
| GET | `api/obiekty` | – | `ObiektKrytyczny[]` (tylko `publiczny: true`!) | wszyscy |
| GET | `api/zgloszenia?zmienioneOd=<ISO UTC>` | – | `Zgloszenie[]` (zamaskowane, z `wynik`) | wszyscy |
| GET | `api/zgloszenia/{id}` | – | `Zgloszenie` albo `404` | wszyscy |
| POST | `api/zgloszenia` | `NoweZgloszenie` | `WynikWyslania` | **tożsamość potwierdzona** |
| POST | `api/zgloszenia/{id}/oceny` | `NowaOcena` | `Zgloszenie` | **tożsamość potwierdzona** |
| POST | `api/zgloszenia/{id}/media?idLokalne=<guid>` | multipart, pole `plik` | `Media` | **tożsamość potwierdzona** |
| POST | `api/zgloszenia/{id}/naduzycia` | `NoweNaduzycie` | `204` | **tożsamość potwierdzona** |
| PUT | `api/zgloszenia/{id}/moderacja` | `DecyzjaModeratora` | `Zgloszenie` | **Moderator / Admin** |
| GET | `api/moderacja` | – | `PanelModeracji` (nadużycia, audyt, log SMS) | **Moderator / Admin** |
| GET | `api/uzytkownicy` | – | `Uzytkownik[]` | moderator (na demo: lista do wyboru) |
| GET | `api/konto` | – | `KontoUzytkownika` (własne, telefon zamaskowany) | zalogowany |
| POST | `api/konto/tozsamosc` | `ProsbaOWeryfikacje` | `WynikWeryfikacji` | zalogowany |
| POST | `api/konto/telefon` | `ProsbaOKod` | `204` (kod idzie SMS-em) | zalogowany |
| POST | `api/konto/telefon/potwierdz` | `PotwierdzenieKodu` | `KontoUzytkownika` | zalogowany |
| PUT | `api/konto/alerty` | `UstawieniaAlertow` | `KontoUzytkownika` | zalogowany |
| POST | `api/sms/przychodzace` | od operatora SMS | `200` | **tylko bramka SMS** (sekret w nagłówku) |

Mapa, alerty zbliżeniowe i alerty SMS są dla wszystkich. **Zgłaszanie, ocenianie, zdjęcia i zgłaszanie
nadużyć wymagają potwierdzonej tożsamości** – tę samą regułę ma front (`OcenaZgloszen.PowodBlokadyZglaszania`).

### Przykład: POST `api/zgloszenia`
```json
{
  "idLokalne": "8c0e7f4a-5a1b-4b0c-9a3e-2f6d1e0b7c11",
  "autorId": 16,
  "kategoriaId": 2,
  "opis": "Woda zalewa parter bloku, starsza osoba nie moze zejsc ze schodow.",
  "adres": null,
  "lat": 52.21985,
  "lng": 21.01372,
  "dokladnoscM": 15,
  "skala": "Lokalna",
  "zagrozenieZycia": "Tak",
  "dataObserwacji": "2026-12-05T18:55:00Z",
  "zrodlo": "Aplikacja"
}
```
Odpowiedź: `{ "zgloszenie": { …całe zdarzenie z "wynik"… }, "dolaczono": false, "powtorzone": false }`.

### Przykład: fragment `Zgloszenie` z GET
```json
{
  "id": 1,
  "status": "CORROBORATED",
  "autorNick": "Mieszkaniec",
  "autorId": 0,
  "kategoriaId": 2,
  "lat": 52.1935, "lng": 21.0262,
  "dataObserwacji": "2026-12-05T18:19:00Z",
  "dataOdebrania": "2026-12-05T18:19:03Z",
  "dataAktualizacji": "2026-12-05T18:52:00Z",
  "wygasaO": "2026-12-05T23:52:00Z",
  "obserwacje": [ … ], "oceny": [ … ], "media": [ … ],
  "wynik": {
    "pewnosc": 78, "niezaleznychZrodel": 5, "ryzyko": "Niskie",
    "priorytet": 20.3, "poziom": "Krytyczne",
    "baza": 8, "mnoznikSkali": 1.3, "mnoznikWplywu": 1.5, "mnoznikTrendu": 1.3, "oczekiwanie": 0.0,
    "ostrzezenie": "MocneOstrzezenie", "promienStrefyM": 250,
    "uzasadnienie": [ "…" ], "wersjaKonfiguracji": "2.0-hackathon", "obliczonoO": "2026-12-05T18:52:00Z"
  }
}
```

### Wartości enumów
| Enum | Wartości |
|---|---|
| `Rola` | `Mieszkaniec`, `Moderator`, `Admin` |
| `StatusKonta` | `Aktywne`, `Nieaktywne` (>30 dni), `Duch` (>90 dni), `Zablokowane` |
| `StatusZgloszenia` | `UNVERIFIED`, `CORROBORATED`, `VERIFIED`, `DISPUTED`, `STALE`, `RESOLVED`, `FALSE_REPORT` |
| `Skala` | `NieWiem`, `Punktowa`, `Lokalna`, `WiekszyObszar`, `Rozlegla`, `BardzoDuza` |
| `Odpowiedz` | `NieWiem`, `Tak`, `Nie` |
| `Wplyw` | `Brak`, `Potencjalny`, `Zagrozony`, `Powazny` |
| `Trend` | `Poprawa`, `Stabilny`, `Pogorszenie`, `Szybkie`, `Gwaltowne` |
| `ZrodloZgloszenia` | `Aplikacja`, `Sms` |
| `TypMediow` / `StatusMediow` | `Zdjecie`, `Film` / `Oczekuje`, `Zaakceptowane`, `Ukryte` |
| `PowodNaduzycia` | `Falszywe`, `Spam`, `DaneWrazliwe`, `NieodpowiednieMedia`, `Inne` |
| `MetodaWeryfikacji` | `Brak`, `MObywatel`, `Bank`, `ProfilZaufany` |
| `PoziomPriorytetu` | `Krytyczne` (P1), `Pilne` (P2), `Wazne` (P3), `Drobne` (P4) |
| `RyzykoManipulacji` | `Niskie`, `Srednie`, `Wysokie` |

---

## 4. Potwierdzenie tożsamości (mObywatel / Profil Zaufany / bank)

**Po co:** jedna prawdziwa osoba = jedno konto. Trolle i farmy kont nie zasypią mapy fałszywkami,
a i tak każdy (także bez konta) widzi mapę i dostaje alerty.

**Prawdziwa wersja – login.gov.pl (Węzeł Krajowy):**
1. Front: `POST api/konto/tozsamosc` z `{ "metoda": "MObywatel" }` (albo `Bank`, `ProfilZaufany`).
2. Backend tworzy żądanie SAML do Węzła Krajowego i odpowiada
   `{ "adresPrzekierowania": "https://…login.gov.pl/…", "konto": null }`.
3. Front przechodzi pod ten adres. Użytkownik loguje się w mObywatelu, banku albo Profilem Zaufanym –
   **Tarcza nie widzi hasła ani danych z dowodu**.
4. Węzeł wraca do backendu (endpoint ACS, np. `api/konto/tozsamosc/powrot`). Backend weryfikuje
   odpowiedź i zapisuje **tylko**:
   - `TozsamoscPotwierdzona = true`, `MetodaWeryfikacji`, `DataWeryfikacji`,
   - `HMAC-SHA256(PESEL, tajny_klucz_serwera)` w kolumnie z indeksem `UNIQUE` – ten sam człowiek nie
     potwierdzi drugiego konta (`409 "Ta osoba ma już konto w Tarczy."`).

   **Nie zapisuje** imienia, nazwiska, PESEL ani daty urodzenia.
5. Backend przekierowuje z powrotem na front: `{adres_frontu}/weryfikacja?powrot=zglos`. Strona wczytuje
   konto od nowa i odblokowuje formularz.

**Wymagania formalne:** podłączenie do Węzła Krajowego wymaga porozumienia z Ministerstwem Cyfryzacji
i certyfikatu. Komercyjna alternatywa to brokerzy tożsamości bankowej (np. mojeID). Na hackathonie
wszystko to **symuluje** `FakeDaneService.PotwierdzTozsamoscAsync` (neutralny ekran „Potwierdź (demo)”,
bez logotypów i bez wyglądu prawdziwych stron logowania).

**Egzekwowanie na serwerze (obowiązkowo – front można obejść):** przed
`POST zgloszenia | oceny | media | naduzycia` wywołaj
```csharp
if (OcenaZgloszen.PowodBlokadyZglaszania(uzytkownik) is { } powod)
    return Results.Text(powod, statusCode: 403);   // np. "Najpierw potwierdź tożsamość (mObywatel, Profil Zaufany albo bank)."
```
To samo dotyczy **webhooka SMS** – numer nadawcy musi należeć do konta z potwierdzoną tożsamością.

---

## 5. Reguły dla poszczególnych endpointów

### POST `api/zgloszenia` (kolejność ma znaczenie)
1. Tożsamość (sekcja 4), kategoria istnieje (`400`), poprawne `lat/lng`, nie `0,0` (`400`).
2. **Idempotencja**: `idLokalne` już jest (w zdarzeniach albo obserwacjach) → zwróć istniejące,
   `powtorzone: true`. Indeks `UNIQUE` na `Zgloszenie.IdLokalne` i `Obserwacja.IdLokalne`.
3. **To samo zgłoszenie przyszło wcześniej SMS-em**: zdarzenie/obserwacja z `zrodlo = Sms`, tego samego
   autora i `Sms.TenSamSkrot(stare.IdLokalne, nowe.IdLokalne)` → podmień `IdLokalne` na pełne, uzupełnij
   dłuższy opis / adres / dokładność, `powtorzone: true`. **Bez duplikatu.**
4. **Agregacja**: `OcenaZgloszen.ZnajdzPodobne(kategoriaId, lat, lng, otwarte)` (ta sama kategoria, ≤ 200 m)
   → dodaj `Obserwacja` do najbliższego, przedłuż `WygasaO` (`PrzedluzWaznosc`), `dolaczono: true`.
5. Inaczej nowe `Zgloszenie`. Pola ustawia **serwer**: `autorNick`, `wagaAutora = WagaGlosu(autor, teraz)`,
   `autorNoweKonto = CzyNoweKonto(...)`, `dataOdebrania = dataAktualizacji = UtcNow`,
   `wygasaO = CzasWygasniecia(UtcNow, kategoria)` (zegar serwera – fałszywy zegar telefonu nic nie da).
6. Na koniec **przelicz** (sekcja 5.6) i zaktualizuj autorowi `OstatniaAktywnosc`.

### POST `api/zgloszenia/{id}/oceny`
1. Tożsamość. Ten sam `idLokalne` głosu → zwróć zdarzenie bez zmian (idempotencja).
2. Własne zgłoszenie → `409 "Nie można oceniać własnego zgłoszenia."`; zamknięte (`RESOLVED`, `FALSE_REPORT`)
   → `409 "To zdarzenie jest już zamknięte."`
3. **Jeden aktywny głos**: usuń poprzedni głos tej osoby, dodaj nowy (`wagaGlosu`, `zNowegoKonta`, `data = UtcNow`).
   `zmiana` (trend) zapisuj tylko przy `czyPotwierdza = true`.
4. Potwierdzenie przedłuża `WygasaO`. Przelicz.

### POST `api/zgloszenia/{id}/media?idLokalne=…`
- `multipart/form-data`, pole `plik`. Front już zmniejsza zdjęcia do JPEG ≤ 1600 px i **usuwa EXIF** (GPS
  z aparatu); serwer i tak powinien usunąć metadane. Filmy: ≤ 25 MB i ≤ 30 s (`413` / `415` z tekstem).
- Idempotencja po `idLokalne`. Status startowy: `Zaakceptowane` dla moderatora albo konta z potwierdzonym
  telefonem i ≥ 60 pkt, inaczej `Oczekuje` (inni widzą je dopiero po akceptacji).
- Media nigdy nie są „dowodem rozstrzygającym” – nie podnoszą automatycznie statusu.

### POST `api/zgloszenia/{id}/naduzycia`
- Tożsamość, idempotencja po `idLokalne`, `LiczbaNaduzyc++`. **Nie usuwa** zdarzenia automatycznie
  (masowe zgłoszenia nadużyć też nie) – trafia do moderatora.

### PUT `api/zgloszenia/{id}/moderacja`
1. Tylko `Moderator` / `Admin`, inaczej `403`.
2. `status`: `VERIFIED` / `RESOLVED` / `FALSE_REPORT` → `Decyzja`. **Punkty tylko przy pierwszej decyzji**
   (`ZweryfikowalId == null`): `OcenaZgloszen.PunktyPoDecyzji(z, status)` → `NowePunkty(...)` tylko
   mieszkańcom. `UNVERIFIED` = cofnij decyzję (punkty zostają).
3. `skala`, `wplyw`, `trend` – ocena moderatora składników priorytetu; `mediaId` + `statusMediow` – moderacja zdjęcia.
4. Każda zmiana → wpis **audytu** (`WpisAudytu`: kto, kiedy, co, notatka). Przelicz.

### 5.6 „Przelicz” – po każdej zmianie zdarzenia (i co minutę w tle)
```csharp
OcenaZgloszen.AktualizujStatus(z, kategoria, teraz);          // UNVERIFIED … STALE
z.Wynik = OcenaZgloszen.Ocen(z, kategoria, obiekty, teraz);   // pewność, ryzyko, priorytet, uzasadnienie
RozeslijSms(z);                                               // sekcja 7 – tylko przy istotnej zmianie
```
Reguły statusu (w kodzie): decyzja moderatora wygrywa; minął `WygasaO` → `STALE` (≠ rozwiązane!);
siła zaprzeczeń ≥ 0,6 → `DISPUTED` (zdarzenie **zostaje** na mapie); pewność ≥ 70 i ≥ 2 niezależne źródła →
`CORROBORATED`. Głosy mieszkańców **nigdy** nie dają `VERIFIED`.

### GET `api/zgloszenia`
- `?zmienioneOd=` (delta sync): zwracaj zdarzenia z `DataAktualizacji >= zmienioneOd`, **także zamknięte**,
  żeby telefon je zaktualizował. Bez parametru – wszystkie.
- Przed wysłaniem: przelicz (statusy zależą od czasu) i **zamaskuj** (sekcja 6) – osobno dla każdego pytającego.

### GET `api/uzytkownicy`
- Przed zwróceniem `u.Status = OcenaZgloszen.WyliczStatusKonta(u, UtcNow)` (konta-duchy mają małą wagę).

---

## 6. Prywatność (obowiązkowo po stronie serwera)

Przed zwróceniem zdarzenia wywołaj na **kopii**: `Prywatnosc.Zamaskuj(kopia, kategoria, pytajacy)`. Robi to:
- nicki i **identyfikatory** innych osób (autor, głosujący, obserwacje, media) → `"Mieszkaniec"` / `0`
  (z ID dałoby się odtworzyć historię ruchu konkretnej osoby). Autor widzi swoje, moderator – wszystko;
- **kategorie wrażliwe** (np. „Osoba potrzebuje pomocy”): współrzędne przyciągnięte do kratki 200 m,
  bez opisu, adresu i zdjęć (`LokalizacjaPrzyblizona = true`);
- media `Oczekuje` / `Ukryte` widzi tylko autor i moderator.

`GET api/obiekty` nie zwraca obiektów z `publiczny: false` (np. wodociągi) – serwer liczy je do priorytetu,
ale nie wysyła ich do telefonów (front i tak filtruje je z mapy; tymczasowa ocena offline po prostu ich
nie uwzględni). Telefon w `KontoUzytkownika` zawsze zamaskowany (`Sms.MaskujTelefon`). Licznik nadużyć
(`liczbaNaduzyc`) widzi tylko moderator.

---

## 7. SMS – na wypadek klęski (brak internetu, jest sieć komórkowa)

### 7.1 Ostrzeżenia SMS (bramka → mieszkańcy)
- Wysyłamy **tylko** gdy `Sms.CzyWyslacOstrzezenie(z, k, wynik)`: status `CORROBORATED` lub `VERIFIED`,
  poziom P1–P2, **nigdy** kategorie wrażliwe (SMS zdradzałby miejsce osoby) i punkty pomocy.
- Do kont z `AlertySms = true`, potwierdzonym telefonem, gdy obszar alertów (środek + promień) styka się
  ze strefą (`Sms.OdlegloscOdObszaru`). Treść: `Sms.TrescOstrzezenia(...)` – GSM-7 bez polskich liter,
  ≤ 160 znaków, **bez linków** (ochrona przed podszywaniem się).
- **Bez powtórzeń**: tabela `(uzytkownikId, zgloszenieId) → wysłany poziom`; ponownie tylko gdy poziom wzrośnie.
- Po włączeniu alertów (`PUT api/konto/alerty`) od razu dosyłamy trwające poważne zdarzenia z obszaru.
- Każdy SMS do logu (`SmsWychodzacy`, widzi moderator w `GET api/moderacja`). Operator: dowolna bramka
  SMS z API HTTP; klucz trzymajcie w konfiguracji serwera, nie w repozytorium.

### 7.2 Zgłoszenie SMS-em (telefon → bramka → backend)
Gdy nie ma internetu, aplikacja układa zgłoszenie w jeden SMS (`Sms.KodZgloszenia`):
```
TARCZA Z <kategoria> <lat> <lng> S<skala> Z<T|N|?> D<dokładność|-> #<8 znaków IdLokalne> <opis>
TARCZA Z 2 52.21985 21.01372 S2 ZT D15 #aad919c8 Woda zalewa parter bloku
```
Webhook `POST api/sms/przychodzace` (wywołuje go operator, sprawdź sekret w nagłówku):
1. numer nadawcy → konto z **potwierdzonym telefonem i tożsamością** (inaczej odrzuć i zaloguj),
2. `Sms.ParsujZgloszenie(tresc, autorId, UtcNow)` → `NoweZgloszenie` z `zrodlo = Sms`
   (`IdLokalne` odtworzone z 8 znaków),
3. dalej **dokładnie jak** `POST api/zgloszenia` (agregacja, przeliczenie, SMS-y do innych),
4. opcjonalnie odpowiedź SMS-em „Przyjęto”.
Gdy wróci internet, telefon dośle pełną wersję (ze zdjęciami) – reguła 5.3 połączy ją bez duplikatu.

---

## 8. Powiadomienia push (gdy aplikacja jest zamknięta) – do zrobienia przez backend

Service worker obsługuje już `push` i kliknięcie powiadomienia. Payload (JSON):
```json
{ "tytul": "Tarcza – P1 Podtopienie", "tresc": "Potwierdza 5 os. Omiń ten teren.", "url": "zgloszenia/1", "tag": "zdarzenie-1" }
```
Backend: Web Push z kluczami VAPID (np. pakiet `WebPush`), endpoint na subskrypcje (np.
`POST api/konto/push`) i te same warunki co dla SMS (7.1). Subskrypcji po stronie frontu jeszcze nie
ma w kontrakcie – to następny krok. Alerty zbliżeniowe (GPS) liczy telefon sam i działają bez internetu.

---

## 9. Tabele w bazie

| Tabela | Klasa | Uwagi |
|---|---|---|
| `Uzytkownik` | `Uzytkownik` | rola zamiast osobnej tabeli `Admin`; `PunktyWiarygodnosci` (start 50); `Zweryfikowany` (telefon); `TozsamoscPotwierdzona` + `MetodaWeryfikacji` + `DataWeryfikacji`; **dodatkowo** kolumna `PeselHmac` (`UNIQUE`, nie wysyłać do klienta) |
| `Konto` | `KontoUzytkownika` | telefon (pełny tylko w bazie), alerty SMS, obszar alertów |
| `Kategoria` | `Kategoria` | waga bazowa, TTL, promień strefy, `Wrazliwa`, `PunktPomocy` – tabela, żeby zmieniać wagi pod kryzys bez kodu; **opcjonalnie** `NumerSluzby`, `NazwaSluzby`, `WskazowkaSluzby` (`NULL` = brak karty „Zgłoś też”). Numery ogólnopolskie: 112 alarmowy, 991 pogotowie energetyczne (łączy z operatorem sieci z danego terenu), 992 gazowe, 994 wodno-kanalizacyjne, 986 straż miejska (tam, gdzie gmina ją ma). Wartości dla 13 kategorii: `FakeDaneService` |
| `ObiektKrytyczny` | `ObiektKrytyczny` | szpitale, DPS-y, szkoły, schrony, wodociągi (`Publiczny`) |
| `Zgloszenie` | `Zgloszenie` | zagregowane zdarzenie (Incident); `IdLokalne` `UNIQUE`; `Wynik` np. jako kolumna JSON |
| `Obserwacja` | `Obserwacja` | kolejne zgłoszenia tego samego zdarzenia (oryginały zostają) |
| `Ocena` | `Ocena` | głosy „nadal jest / nie ma”; `UNIQUE(ZgloszenieId, UzytkownikId)` |
| `Media` | `Media` | pliki w Blob Storage, w bazie URL + status |
| `Naduzycie` | `ZgloszenieNaduzycia` | zgłoszenia nadużyć |
| `Audyt` | `WpisAudytu` | każda zmiana ocen, moderacji, ról, weryfikacji tożsamości |
| `SmsWyslany` | `SmsWychodzacy` | log ostrzeżeń + tabela „bez powtórzeń” |

Dane startowe (13 kategorii z wagami, obiekty, użytkownicy, scenariusz „blackout + ulewa w Warszawie”) są
w konstruktorze `FakeDaneService` – można je skopiować do `HasData(...)` albo seedera.

---

## 10. Szkic backendu (Minimal API + EF Core)

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<TarczaDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Tarcza")));
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins("http://localhost:5074").AllowAnyHeader().AllowAnyMethod()));
var app = builder.Build();
app.UseCors();

// Hackathon: kto pyta = nagłówek X-Demo-Uzytkownik. Docelowo: JWT po logowaniu.
static async Task<Uzytkownik?> Ja(HttpContext http, TarczaDb db) =>
    int.TryParse(http.Request.Headers["X-Demo-Uzytkownik"], out var id) ? await db.Uzytkownicy.FindAsync(id) : null;

app.MapPost(KontraktApi.OcenyWzor, async (int id, NowaOcena o, HttpContext http, TarczaDb db) =>
{
    var u = await Ja(http, db);
    if (OcenaZgloszen.PowodBlokadyZglaszania(u) is { } powod) return Results.Text(powod, statusCode: 403);
    var z = await db.Zgloszenia.Include(x => x.Oceny).Include(x => x.Obserwacje).Include(x => x.Media)
                               .FirstOrDefaultAsync(x => x.Id == id);
    if (z is null) return Results.NotFound();
    if (z.Oceny.Any(x => x.IdLokalne == o.IdLokalne)) return Results.Ok(await DlaPytajacego(z, u!, db));
    if (z.AutorId == u!.Id) return Results.Conflict("Nie można oceniać własnego zgłoszenia.");
    if (!OcenaZgloszen.CzyOtwarte(z.Status)) return Results.Conflict("To zdarzenie jest już zamknięte.");

    var teraz = DateTime.UtcNow;
    var kategoria = await db.Kategorie.FindAsync(z.KategoriaId);
    z.Oceny.RemoveAll(x => x.UzytkownikId == u.Id);                       // jeden aktywny głos
    z.Oceny.Add(new Ocena
    {
        IdLokalne = o.IdLokalne, UzytkownikId = u.Id, UzytkownikNick = u.Nick, CzyPotwierdza = o.CzyPotwierdza,
        Zmiana = o.CzyPotwierdza ? o.Zmiana : null, WagaGlosu = OcenaZgloszen.WagaGlosu(u, teraz),
        ZNowegoKonta = OcenaZgloszen.CzyNoweKonto(u, teraz), Data = teraz
    });
    if (o.CzyPotwierdza) z.WygasaO = OcenaZgloszen.PrzedluzWaznosc(z, kategoria, teraz);
    z.DataAktualizacji = teraz;
    OcenaZgloszen.AktualizujStatus(z, kategoria, teraz);
    z.Wynik = OcenaZgloszen.Ocen(z, kategoria, await db.Obiekty.ToListAsync(), teraz);
    u.OstatniaAktywnosc = teraz;
    await db.SaveChangesAsync();
    // + RozeslijSms(z), wpis audytu
    return Results.Ok(await DlaPytajacego(z, u, db));
});

// Kopia + maskowanie – klient nigdy nie dostaje obiektu "z bazy"
static async Task<Zgloszenie> DlaPytajacego(Zgloszenie z, Uzytkownik pytajacy, TarczaDb db)
{
    var kopia = JsonSerializer.Deserialize<Zgloszenie>(JsonSerializer.Serialize(z))!;
    Prywatnosc.Zamaskuj(kopia, await db.Kategorie.FindAsync(z.KategoriaId), pytajacy);
    return kopia;
}

app.Run();

public class TarczaDb(DbContextOptions<TarczaDb> o) : DbContext(o)
{
    // DbSet-y: Uzytkownicy, Konta, Kategorie, Obiekty, Zgloszenia, Obserwacje, Oceny, Media, Naduzycia, Audyt, Sms
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Zgloszenie>().HasIndex(z => z.IdLokalne).IsUnique();
        b.Entity<Zgloszenie>().OwnsOne(z => z.Wynik, w => w.ToJson());
        b.Entity<Obserwacja>().HasIndex(x => x.IdLokalne).IsUnique();
        b.Entity<Ocena>().HasIndex(x => new { x.ZgloszenieId, x.UzytkownikId }).IsUnique();
    }

    // Daty z bazy zawsze jako UTC – inaczej JSON nie ma "Z" i front przesuwa godziny
    protected override void ConfigureConventions(ModelConfigurationBuilder c) =>
        c.Properties<DateTime>().HaveConversion<UtcConverter>();
}

public class UtcConverter() : ValueConverter<DateTime, DateTime>(
    v => v.ToUniversalTime(), v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
```

---

## 11. Co robi front, gdy nie ma sieci

- **Kolejka wysyłki** (`localStorage`, klucz `tarcza-kolejka`): zgłoszenia, głosy, nadużycia, zdjęcia.
  Priorytety: T0 zagrożenie życia → T1 nowe zgłoszenia → T2 głosy i nadużycia → T3 zdjęcia i filmy.
  Statusy: Zapisane w telefonie → Czeka na sieć → Wysłane (czeka na potwierdzenie) → Przyjęte / Odrzucone.
  Ponowienia z rosnącą przerwą (5 s … 5 min). Dzięki `idLokalne` ponowienie nie robi duplikatu.
- **Zdjęcia** czekają w IndexedDB (`tarcza-media`) i idą dopiero po tekście – nie blokują zgłoszenia.
- **Dane** (zdarzenia, kategorie, obiekty) są zapamiętane z datą – bez sieci front pokazuje „Dane z 14:32”
  i ostrzega, że mogły pojawić się nowe zagrożenia. Delta sync po powrocie sieci.
- **Pilne zgłoszenie** (zagrożenie życia) bez internetu: aplikacja od razu proponuje wysłanie SMS-em (sekcja 7.2).
- **Alerty zbliżeniowe** liczy telefon z GPS na zapisanych strefach – działają bez internetu.
- **Potwierdzenie tożsamości** wymaga internetu, ale tylko raz – potem można zgłaszać także offline.
