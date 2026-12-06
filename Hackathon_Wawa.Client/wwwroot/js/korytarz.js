// Mapa "Bezpiecznego korytarza": MapLibre GL + PMTiles.
//
// Podkład (pierwszy dostępny):
//   1. 'pmtiles' – mapa wektorowa Warszawy zapisana w IndexedDB (działa w 100% offline),
//   2. 'osm'     – kafelki rastrowe OpenStreetMap z internetu,
//   3. 'brak'    – samo tło: strefy, punkty i trasa rysują się dalej (bez sieci i bez pobranej mapy).
// Biblioteki (lib/maplibre-gl, lib/pmtiles) ładujemy dopiero na tej stronie; service worker trzyma je offline.
// Blazor woła: korytarz.utworz(id, dotnet, opcje), korytarz.ustawDane(id, {...}), korytarz.mapaOffline.pobierz(...) itd.
window.korytarz = (function () {
    const mapy = {};
    const KLUCZ_MAPY = 'warszawa.pmtiles';
    const CENTRUM = [21.0122, 52.2297];
    const PUSTE = { type: 'FeatureCollection', features: [] };
    const WARSTWY_DANYCH = ['strefy', 'zrodla', 'punkty', 'trasa', 'cel', 'start', 'pozycja'];

    const koloryPunktow = { PunktZbiorki: '#2F9E44', Szpital: '#C2255C', Schron: '#5F3DC4', Studnia: '#1098AD', Apteka: '#364FC7' };
    const koloryStref = { Chemiczne: '#E8590C', Pozar: '#D62828', Zalanie: '#1C7ED6', Statyczne: '#F59F00' };
    const KOLOR_TRASY = '#0CA678';

    const palety = {
        light: {
            tlo: '#EEF0EC', lad: '#F2EFE9', woda: '#A9CCE3', park: '#CFE8B4', las: '#B3D69E', szpital: '#F6DDE4',
            budynek: '#DCD4CC', droga: '#FFFFFF', drogaObrys: '#CBC3B8', glowna: '#FCE3B4', szybka: '#F7C3A8',
            sciezka: '#A99C8C', kolej: '#9AA0A6', obrysTrasy: '#0B3D2E', etykieta: '#14202E'
        },
        dark: {
            tlo: '#141A21', lad: '#18202A', woda: '#0D2738', park: '#1C3122', las: '#18301F', szpital: '#3A2230',
            budynek: '#28303A', droga: '#38424E', drogaObrys: '#222A33', glowna: '#5B4B33', szybka: '#6A4036',
            sciezka: '#4C5560', kolej: '#59616B', obrysTrasy: '#E6FCF5', etykieta: '#E3EAF1'
        }
    };

    function bezpieczny(tekst) {
        const div = document.createElement('div');
        div.textContent = tekst == null ? '' : String(tekst);
        return div.innerHTML;
    }

    // ---------- Leniwe ładowanie bibliotek ----------
    let ladowanie = null;
    function dolaczSkrypt(src) {
        return new Promise(function (ok, blad) {
            const s = document.createElement('script');
            s.src = src;
            s.onload = ok;
            s.onerror = function () { blad(new Error('Nie udało się wczytać ' + src)); };
            document.head.appendChild(s);
        });
    }
    function dolaczStyl(href) {
        if (document.querySelector('link[href="' + href + '"]')) return Promise.resolve();
        return new Promise(function (ok) {
            const l = document.createElement('link');
            l.rel = 'stylesheet';
            l.href = href;
            l.onload = ok;
            l.onerror = ok;   // bez stylów mapa i tak działa
            document.head.appendChild(l);
        });
    }
    function zaladujBiblioteki() {
        if (window.maplibregl && window.pmtiles) return Promise.resolve();
        if (!ladowanie) {
            ladowanie = Promise.all([
                dolaczStyl('lib/maplibre-gl/maplibre-gl.css'),
                window.maplibregl ? Promise.resolve() : dolaczSkrypt('lib/maplibre-gl/maplibre-gl.js'),
                window.pmtiles ? Promise.resolve() : dolaczSkrypt('lib/pmtiles/pmtiles.js')
            ]).catch(function (e) { ladowanie = null; throw e; });
        }
        return ladowanie;
    }

    // ---------- Mapa offline (PMTiles w IndexedDB) ----------
    const nazwaBazy = 'tarcza-mapy', magazyn = 'pliki', kluczRekordu = 'warszawa';
    function baza() {
        return new Promise(function (ok, blad) {
            const z = indexedDB.open(nazwaBazy, 1);
            z.onupgradeneeded = function () { z.result.createObjectStore(magazyn); };
            z.onsuccess = function () { ok(z.result); };
            z.onerror = function () { blad(z.error); };
        });
    }
    function transakcja(tryb, dzialanie) {
        return baza().then(function (db) {
            return new Promise(function (ok, blad) {
                const t = db.transaction(magazyn, tryb);
                const zadanie = dzialanie(t.objectStore(magazyn));
                t.oncomplete = function () { ok(zadanie && zadanie.result); };
                t.onerror = function () { blad(t.error); };
                t.onabort = function () { blad(t.error); };
            });
        });
    }
    function odczytajMape() {
        return transakcja('readonly', function (s) { return s.get(kluczRekordu); }).catch(function () { return null; });
    }

    let protokol = null;
    let podlaczona = false;
    function protokolPmtiles() {
        if (!protokol) {
            protokol = new pmtiles.Protocol();
            maplibregl.addProtocol('pmtiles', protokol.tile);
        }
        return protokol;
    }
    async function podlaczMapeOffline() {
        if (podlaczona) return true;
        const zapis = await odczytajMape();
        if (!zapis || !zapis.blob) return false;
        const archiwum = new pmtiles.PMTiles(new pmtiles.FileSource(new File([zapis.blob], KLUCZ_MAPY)));
        await archiwum.getHeader();   // rzuca wyjątek, gdy plik jest uszkodzony
        protokolPmtiles().add(archiwum);
        podlaczona = true;
        return true;
    }

    async function wybierzPodklad(online) {
        try {
            if (await podlaczMapeOffline()) return 'pmtiles';
        } catch (e) {
            console.warn('Mapa offline nie działa:', e);
        }
        return online ? 'osm' : 'brak';
    }

    const mapaOffline = {
        stan: async function () {
            const zapis = await odczytajMape();
            return zapis ? { zapisana: true, rozmiar: zapis.rozmiar || 0, zapisano: zapis.zapisano || null } : { zapisana: false, rozmiar: 0, zapisano: null };
        },
        // Pobiera plik PMTiles z postępem (dotnet.PostepPobierania) i zapisuje w IndexedDB
        pobierz: async function (url, dotnet) {
            let odpowiedz;
            try {
                odpowiedz = await fetch(url, { cache: 'no-store' });
            } catch (e) {
                return { ok: false, blad: 'Brak połączenia – mapę offline pobierz, gdy masz internet.' };
            }
            if (!odpowiedz.ok) {
                return { ok: false, blad: odpowiedz.status === 404
                    ? 'Na serwerze nie ma pliku mapy (' + url + '). Przygotuj go skryptem tools/przygotuj-mape-offline.ps1.'
                    : 'Serwer zwrócił błąd ' + odpowiedz.status + '.' };
            }
            const calosc = Number(odpowiedz.headers.get('Content-Length')) || 0;
            const czytnik = odpowiedz.body.getReader();
            const kawalki = [];
            let pobrano = 0, ostatnio = 0;
            for (; ;) {
                const { done, value } = await czytnik.read();
                if (done) break;
                kawalki.push(value);
                pobrano += value.length;
                if (dotnet && Date.now() - ostatnio > 300) {
                    ostatnio = Date.now();
                    dotnet.invokeMethodAsync('PostepPobierania', pobrano, calosc).catch(function () { });
                }
            }
            const blob = new Blob(kawalki, { type: 'application/vnd.pmtiles' });
            const naglowek = new Uint8Array(await blob.slice(0, 8).arrayBuffer());
            if (String.fromCharCode.apply(null, naglowek.slice(0, 7)) !== 'PMTiles' || naglowek[7] !== 3) {
                return { ok: false, blad: 'Pobrany plik nie jest mapą PMTiles (wersja 3).' };
            }
            try {
                await transakcja('readwrite', function (s) {
                    return s.put({ blob: blob, rozmiar: blob.size, zapisano: new Date().toISOString(), zrodlo: url }, kluczRekordu);
                });
            } catch (e) {
                return { ok: false, blad: 'Za mało miejsca w pamięci telefonu na mapę offline.' };
            }
            podlaczona = false;   // podłączymy nową wersję przy przeładowaniu podkładu
            return { ok: true, rozmiar: blob.size };
        },
        usun: async function () {
            await transakcja('readwrite', function (s) { return s.delete(kluczRekordu); });
            podlaczona = false;
        }
    };

    // ---------- Styl mapy ----------
    function warstwyPmtiles(P) {
        const drogi = ['minor_road', 'major_road', 'highway', 'other'];
        const szerokosc = function (mnoznik) {
            return ['interpolate', ['exponential', 1.6], ['zoom'],
                10, ['*', mnoznik, ['match', ['get', 'kind'], 'highway', 1.6, 'major_road', 1.1, 0.35]],
                18, ['*', mnoznik, ['match', ['get', 'kind'], 'highway', 22, 'major_road', 16, 9]]];
        };
        return [
            { id: 'pm-ziemia', type: 'fill', source: 'baza', 'source-layer': 'earth', paint: { 'fill-color': P.lad } },
            {
                id: 'pm-pokrycie', type: 'fill', source: 'baza', 'source-layer': 'landcover',
                paint: { 'fill-color': ['match', ['get', 'kind'], ['forest', 'wood'], P.las, P.park], 'fill-opacity': 0.6 }
            },
            {
                id: 'pm-teren', type: 'fill', source: 'baza', 'source-layer': 'landuse',
                filter: ['in', ['get', 'kind'], ['literal', ['park', 'garden', 'grass', 'meadow', 'recreation_ground', 'playground',
                    'golf_course', 'nature_reserve', 'cemetery', 'pitch', 'village_green', 'allotments', 'forest', 'wood', 'hospital']]],
                paint: { 'fill-color': ['match', ['get', 'kind'], ['forest', 'wood'], P.las, 'hospital', P.szpital, P.park] }
            },
            { id: 'pm-woda', type: 'fill', source: 'baza', 'source-layer': 'water', paint: { 'fill-color': P.woda } },
            { id: 'pm-budynki', type: 'fill', source: 'baza', 'source-layer': 'buildings', minzoom: 13, paint: { 'fill-color': P.budynek, 'fill-opacity': 0.9 } },
            {
                id: 'pm-sciezki', type: 'line', source: 'baza', 'source-layer': 'roads', minzoom: 14,
                filter: ['==', ['get', 'kind'], 'path'],
                paint: { 'line-color': P.sciezka, 'line-width': ['interpolate', ['linear'], ['zoom'], 14, 0.5, 18, 2], 'line-dasharray': [2, 1.5] }
            },
            {
                id: 'pm-kolej', type: 'line', source: 'baza', 'source-layer': 'roads',
                filter: ['==', ['get', 'kind'], 'rail'],
                paint: { 'line-color': P.kolej, 'line-width': ['interpolate', ['linear'], ['zoom'], 10, 0.6, 18, 2.5] }
            },
            {
                id: 'pm-drogi-obrys', type: 'line', source: 'baza', 'source-layer': 'roads',
                filter: ['in', ['get', 'kind'], ['literal', drogi]],
                layout: { 'line-cap': 'round', 'line-join': 'round' },
                paint: { 'line-color': P.drogaObrys, 'line-width': szerokosc(1.25) }
            },
            {
                id: 'pm-drogi', type: 'line', source: 'baza', 'source-layer': 'roads',
                filter: ['in', ['get', 'kind'], ['literal', drogi]],
                layout: { 'line-cap': 'round', 'line-join': 'round' },
                paint: {
                    'line-color': ['match', ['get', 'kind'], 'highway', P.szybka, 'major_road', P.glowna, P.droga],
                    'line-width': szerokosc(1)
                }
            }
        ];
    }

    function filtrPunktow(m) {
        return m.typy ? ['in', ['get', 'typ'], ['literal', m.typy]] : null;
    }

    function warstwyDanych(m) {
        const P = palety[m.motyw] || palety.light;
        const kolorStrefy = ['match', ['get', 'rodzaj'], 'Chemiczne', koloryStref.Chemiczne, 'Pozar', koloryStref.Pozar,
            'Zalanie', koloryStref.Zalanie, 'Brak', '#495057', koloryStref.Statyczne];
        const kolorPunktu = ['match', ['get', 'typ'], 'PunktZbiorki', koloryPunktow.PunktZbiorki, 'Szpital', koloryPunktow.Szpital,
            'Schron', koloryPunktow.Schron, 'Studnia', koloryPunktow.Studnia, koloryPunktow.Apteka];
        const punkty = {
            id: 'k-punkty', type: 'circle', source: 'k-punkty',
            paint: {
                'circle-color': kolorPunktu,
                'circle-radius': ['interpolate', ['linear'], ['zoom'], 10, 3, 14, 6, 17, 9],
                'circle-stroke-color': '#FFFFFF',
                'circle-stroke-width': ['interpolate', ['linear'], ['zoom'], 10, 0.5, 14, 1.5]
            }
        };
        const filtr = filtrPunktow(m);
        if (filtr) punkty.filter = filtr;
        return [
            {
                id: 'k-strefy-wypelnienie', type: 'fill', source: 'k-strefy',
                paint: { 'fill-color': kolorStrefy, 'fill-opacity': ['case', ['==', ['get', 'potwierdzona'], true], 0.3, 0.16] }
            },
            {
                id: 'k-strefy-obrys', type: 'line', source: 'k-strefy', filter: ['==', ['get', 'potwierdzona'], true],
                paint: { 'line-color': kolorStrefy, 'line-width': 2 }
            },
            {
                id: 'k-strefy-obrys-niepewne', type: 'line', source: 'k-strefy', filter: ['==', ['get', 'potwierdzona'], false],
                paint: { 'line-color': kolorStrefy, 'line-width': 2, 'line-dasharray': [3, 2] }
            },
            {
                id: 'k-trasa-obrys', type: 'line', source: 'k-trasa',
                layout: { 'line-cap': 'round', 'line-join': 'round' },
                paint: { 'line-color': P.obrysTrasy, 'line-width': ['interpolate', ['linear'], ['zoom'], 10, 5, 16, 10], 'line-opacity': 0.85 }
            },
            {
                id: 'k-trasa', type: 'line', source: 'k-trasa', filter: ['!=', ['get', 'zrodlo'], 'Offline'],
                layout: { 'line-cap': 'round', 'line-join': 'round' },
                paint: { 'line-color': KOLOR_TRASY, 'line-width': ['interpolate', ['linear'], ['zoom'], 10, 3, 16, 6] }
            },
            {
                id: 'k-trasa-offline', type: 'line', source: 'k-trasa', filter: ['==', ['get', 'zrodlo'], 'Offline'],
                layout: { 'line-join': 'round' },
                paint: { 'line-color': KOLOR_TRASY, 'line-width': ['interpolate', ['linear'], ['zoom'], 10, 3, 16, 6], 'line-dasharray': [1.5, 1] }
            },
            punkty,

            {
                id: 'k-cel', type: 'circle', source: 'k-cel',
                paint: { 'circle-radius': 15, 'circle-color': 'rgba(0,0,0,0)', 'circle-stroke-color': KOLOR_TRASY, 'circle-stroke-width': 4 }
            },
            {
                id: 'k-start', type: 'circle', source: 'k-start',
                paint: { 'circle-radius': 8, 'circle-color': P.etykieta, 'circle-stroke-color': '#FFFFFF', 'circle-stroke-width': 3 }
            },
            {
                id: 'k-pozycja-halo', type: 'circle', source: 'k-pozycja',
                paint: { 'circle-radius': 18, 'circle-color': '#1F5FAD', 'circle-opacity': 0.18 }
            },
            {
                id: 'k-pozycja', type: 'circle', source: 'k-pozycja',
                paint: { 'circle-radius': 7, 'circle-color': '#1F5FAD', 'circle-stroke-color': '#FFFFFF', 'circle-stroke-width': 2.5 }
            }
        ];
    }

    // Cały styl z bieżącego stanu – ten sam przy tworzeniu i przy zmianie podkładu
    function styl(m) {
        const P = palety[m.motyw] || palety.light;
        const zrodla = {};
        let warstwy = [{ id: 'tlo', type: 'background', paint: { 'background-color': m.podklad === 'pmtiles' ? P.lad : P.tlo } }];
        if (m.podklad === 'pmtiles') {
            zrodla.baza = { type: 'vector', url: 'pmtiles://' + KLUCZ_MAPY, attribution: '© OpenStreetMap · Protomaps' };
            warstwy = warstwy.concat(warstwyPmtiles(P));
        } else if (m.podklad === 'osm') {
            zrodla.osm = {
                type: 'raster', tiles: ['https://tile.openstreetmap.org/{z}/{x}/{y}.png'], tileSize: 256, maxzoom: 19,
                attribution: '© OpenStreetMap'
            };
            warstwy.push({
                id: 'osm', type: 'raster', source: 'osm',
                paint: m.motyw === 'dark' ? { 'raster-brightness-max': 0.7, 'raster-saturation': -0.4, 'raster-contrast': 0.1 } : {}
            });
        }
        WARSTWY_DANYCH.forEach(function (nazwa) {
            zrodla['k-' + nazwa] = { type: 'geojson', data: m.dane[nazwa] };
        });
        zrodla['k-punkty'].attribution = 'Punkty: © OpenStreetMap (ODbL)';
        return { version: 8, sources: zrodla, layers: warstwy.concat(warstwyDanych(m)) };
    }

    // ---------- Dymki ----------
    const nazwyTypow = { PunktZbiorki: 'Punkt zbiórki', Szpital: 'Szpital', Schron: 'Schron', Studnia: 'Studnia oligoceńska', Apteka: 'Apteka' };

    function dymekPunktu(m, cechy, lngLat) {
        const p = cechy.properties;
        const div = document.createElement('div');
        div.className = 'k-dymek';
        div.innerHTML =
            '<span class="k-dymek-typ" style="--kolor:' + (koloryPunktow[p.typ] || '#555') + '">' + bezpieczny(nazwyTypow[p.typ] || p.typ) + '</span>' +
            '<strong>' + bezpieczny(p.nazwa) + '</strong>' +
            (p.adres ? '<div class="k-dymek-meta"><i class="bi bi-geo-alt"></i> ' + bezpieczny(p.adres) + '</div>' : '') +
            (p.godziny ? '<div class="k-dymek-meta"><i class="bi bi-clock"></i> ' + bezpieczny(p.godziny) + '</div>' : '');
        const przycisk = document.createElement('button');
        przycisk.type = 'button';
        przycisk.className = 'k-dymek-przycisk';
        przycisk.innerHTML = '<i class="bi bi-signpost-split"></i> Prowadź tutaj';
        div.appendChild(przycisk);
        const dymek = new maplibregl.Popup({ maxWidth: '280px', offset: 10 }).setLngLat(lngLat).setDOMContent(div).addTo(m.mapa);
        przycisk.addEventListener('click', function () {
            dymek.remove();
            m.dotnet.invokeMethodAsync('WybranoPunkt', String(p.id)).catch(function () { });
        });
    }

    function ikonaZgloszenia(klasa) {
        return typeof klasa === 'string' && /^bi-[a-z0-9-]+$/.test(klasa) ? klasa : 'bi-exclamation-triangle';
    }

    function kolorZgloszenia(rodzaj) {
        return rodzaj === 'Brak' ? '#495057' : (koloryStref[rodzaj] || koloryStref.Statyczne);
    }

    function ustawZnacznikiZgloszen(m) {
        m.znacznikiZgloszen.forEach(marker => marker.remove());
        m.znacznikiZgloszen = m.dane.zrodla.features.map(cecha => {
            const p = cecha.properties;
            const wspolrzedne = cecha.geometry.coordinates;
            const przycisk = document.createElement('button');
            przycisk.type = 'button';
            przycisk.className = 'k-znacznik-zgloszenia';
            przycisk.style.setProperty('--kolor-zgloszenia', kolorZgloszenia(p.rodzaj));
            przycisk.setAttribute('aria-label', p.nazwa);
            const ikona = document.createElement('i');
            ikona.className = 'bi ' + ikonaZgloszenia(p.ikona);
            ikona.setAttribute('aria-hidden', 'true');
            przycisk.append(ikona);
            przycisk.addEventListener('click', event => {
                event.stopPropagation();
                if (m.trybWyboru) {
                    m.dotnet.invokeMethodAsync('KliknietoMape', wspolrzedne[1], wspolrzedne[0]).catch(() => {});
                    return;
                }
                dymekStref(m, [cecha], wspolrzedne);
            });
            return new maplibregl.Marker({ element: przycisk }).setLngLat(wspolrzedne).addTo(m.mapa);
        });
    }

    function dymekStref(m, cechy, lngLat) {
        const widziane = {};
        const lista = cechy.filter(function (c) {
            if (widziane[c.properties.id]) return false;
            widziane[c.properties.id] = true;
            return true;
        });
        let html = '<div class="k-dymek">';
        lista.forEach(function (c) {
            const p = c.properties;
            const reportId = Number(p.zgloszenieId);
            const szczegoly = Number.isSafeInteger(reportId) && reportId > 0
                ? '<a href="' + new URL('zgloszenia/' + reportId, document.baseURI).href + '">Otwórz zgłoszenie</a>'
                : '';
            html += '<div class="k-dymek-strefa"><span class="k-dymek-typ" style="--kolor:' + kolorZgloszenia(p.rodzaj) + '">' +
                '<i class="bi ' + ikonaZgloszenia(p.ikona) + '" aria-hidden="true"></i> ' + bezpieczny(p.nazwa) + '</span>' +
                '<div class="k-dymek-meta">' + (p.potwierdzona ? '<i class="bi bi-people-fill"></i> potwierdzone' : '<i class="bi bi-question-circle"></i> niepotwierdzone') +
                (p.zasieg ? ' · zasięg ' + bezpieczny(p.zasieg) : '') + '</div>' +
                '<div class="k-dymek-opis">' + bezpieczny(p.opis) + '</div>' + szczegoly + '</div>';
        });
        html += '</div>';
        new maplibregl.Popup({ maxWidth: '300px' }).setLngLat(lngLat).setHTML(html).addTo(m.mapa);
    }

    function podepnijZdarzenia(m) {
        const mapa = m.mapa;
        mapa.on('click', function (e) {
            const obszar = [[e.point.x - 6, e.point.y - 6], [e.point.x + 6, e.point.y + 6]];
            const warstwy = ['k-punkty', 'k-strefy-wypelnienie'].filter(function (w) { return mapa.getLayer(w); });
            const trafione = mapa.queryRenderedFeatures(obszar, { layers: warstwy });
            const punkt = trafione.find(function (c) { return c.layer.id === 'k-punkty'; });

            if (punkt && !m.trybWyboru) { dymekPunktu(m, punkt, punkt.geometry.coordinates); return; }
            const strefy = trafione.filter(function (c) { return c.layer.id === 'k-strefy-wypelnienie'; });
            if (strefy.length > 0 && !m.trybWyboru) { dymekStref(m, strefy, e.lngLat); return; }
            m.dotnet.invokeMethodAsync('KliknietoMape', e.lngLat.lat, e.lngLat.lng).catch(function () { });
        });
        mapa.on('mouseenter', 'k-punkty', function () { if (!m.trybWyboru) mapa.getCanvas().style.cursor = 'pointer'; });
        mapa.on('mouseleave', 'k-punkty', function () { mapa.getCanvas().style.cursor = m.trybWyboru ? 'crosshair' : ''; });
    }

    // ---------- API dla Blazora ----------
    async function utworz(id, dotnet, opcje) {
        usun(id);
        opcje = opcje || {};
        try {
            await zaladujBiblioteki();
        } catch (e) {
            console.warn(e);
            return { ok: false, podklad: 'brak' };
        }
        const element = document.getElementById(id);
        if (!element || !window.maplibregl) return { ok: false, podklad: 'brak' };

        const m = { dotnet: dotnet, dane: {}, typy: null, motyw: opcje.motyw === 'dark' ? 'dark' : 'light', podklad: 'brak', gotowa: false, trybWyboru: false };
        m.znacznikiZgloszen = [];
        WARSTWY_DANYCH.forEach(function (n) { m.dane[n] = PUSTE; });
        m.podklad = await wybierzPodklad(!!opcje.online);
        try {
            m.mapa = new maplibregl.Map({
                container: element,
                style: styl(m),
                center: opcje.centrum ? [opcje.centrum.lng, opcje.centrum.lat] : CENTRUM,
                zoom: opcje.centrum ? 14 : 12,
                maxZoom: 18,
                attributionControl: { compact: true }
            });
        } catch (e) {
            console.warn('MapLibre (WebGL) nie działa:', e);
            return { ok: false, podklad: 'brak' };
        }
        m.mapa.addControl(new maplibregl.NavigationControl({ visualizePitch: false }), 'top-right');
        m.mapa.addControl(new maplibregl.ScaleControl({ unit: 'metric' }), 'bottom-left');
        m.mapa.on('load', function () {
            m.gotowa = true;
            WARSTWY_DANYCH.forEach(function (n) { zastosuj(m, n); });
            if (m.dopasujPoZaladowaniu) { pokazTrase(id); m.dopasujPoZaladowaniu = false; }
        });
        podepnijZdarzenia(m);
        mapy[id] = m;
        return { ok: true, podklad: m.podklad };
    }

    function zastosuj(m, nazwa) {
        const zrodlo = m.gotowa && m.mapa.getSource('k-' + nazwa);
        if (zrodlo) zrodlo.setData(m.dane[nazwa]);
    }

    // dane: { strefy?, zrodla?, punkty?, trasa?, cel?, start?, pozycja? } – tylko zmienione warstwy
    function ustawDane(id, dane) {
        const m = mapy[id];
        if (!m || !dane) return;
        Object.keys(dane).forEach(function (nazwa) {
            if (WARSTWY_DANYCH.indexOf(nazwa) < 0) return;
            m.dane[nazwa] = dane[nazwa] || PUSTE;
            if (nazwa === 'zrodla') {
                ustawZnacznikiZgloszen(m);
                return;
            }
            zastosuj(m, nazwa);
        });
    }

    function ustawTypy(id, typy) {
        const m = mapy[id];
        if (!m) return;
        m.typy = typy;
        if (m.gotowa && m.mapa.getLayer('k-punkty')) m.mapa.setFilter('k-punkty', filtrPunktow(m));
    }

    function ustawTrybWyboru(id, wlaczony) {
        const m = mapy[id];
        if (!m) return;
        m.trybWyboru = !!wlaczony;
        m.mapa.getCanvas().style.cursor = wlaczony ? 'crosshair' : '';
    }

    function granice(wspolrzedne) {
        const b = new maplibregl.LngLatBounds(wspolrzedne[0], wspolrzedne[0]);
        wspolrzedne.forEach(function (w) { b.extend(w); });
        return b;
    }

    // Przybliża mapę do trasy (albo do stref i startu, gdy trasy brak)
    function pokazTrase(id) {
        const m = mapy[id];
        if (!m) return;
        if (!m.gotowa) { m.dopasujPoZaladowaniu = true; return; }
        let wspolrzedne = [];
        (m.dane.trasa.features || []).forEach(function (f) { wspolrzedne = wspolrzedne.concat(f.geometry.coordinates); });
        if (wspolrzedne.length === 0) {
            (m.dane.start.features || []).forEach(function (f) { wspolrzedne.push(f.geometry.coordinates); });
            (m.dane.zrodla.features || []).forEach(function (f) { wspolrzedne.push(f.geometry.coordinates); });
        }
        if (wspolrzedne.length === 0) return;
        if (wspolrzedne.length === 1) { m.mapa.easeTo({ center: wspolrzedne[0], zoom: 15 }); return; }
        const szerokie = window.matchMedia('(min-width: 900px)').matches;
        m.mapa.fitBounds(granice(wspolrzedne), { padding: szerokie ? 70 : 36, maxZoom: 16, duration: 600 });
    }

    function wysrodkuj(id, lat, lng, zoom) {
        const m = mapy[id];
        if (m) m.mapa.easeTo({ center: [lng, lat], zoom: Math.max(m.mapa.getZoom(), zoom || 15) });
    }

    async function przeladujPodklad(id, online) {
        const m = mapy[id];
        if (!m) return 'brak';
        m.podklad = await wybierzPodklad(!!online);
        m.mapa.setStyle(styl(m));
        return m.podklad;
    }

    function usun(id) {
        const m = mapy[id];
        if (!m) return;
        m.znacznikiZgloszen.forEach(marker => marker.remove());
        try { m.mapa && m.mapa.remove(); } catch (e) { }
        delete mapy[id];
    }

    return {
        utworz: utworz,
        ustawDane: ustawDane,
        ustawTypy: ustawTypy,
        ustawTrybWyboru: ustawTrybWyboru,
        pokazTrase: pokazTrase,
        wysrodkuj: wysrodkuj,
        przeladujPodklad: przeladujPodklad,
        usun: usun,
        mapaOffline: mapaOffline
    };
})();
