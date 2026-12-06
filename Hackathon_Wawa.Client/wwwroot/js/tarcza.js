// JavaScript dla rzeczy, których Blazor nie robi sam:
// mapa (Leaflet) ze strefami i Twoją pozycją, GPS, alarm (dźwięk, wibracja, powiadomienie),
// zdjęcia i filmy w pamięci telefonu (IndexedDB), SMS, pamięć przeglądarki, połączenie i motyw.
// Blazor woła te funkcje przez IJSRuntime, np. JS.InvokeVoidAsync("tarcza.pokazMape", id).
window.tarcza = (function () {
    const mapy = {};
    const centrum = [52.2297, 21.0122]; // Warszawa

    // Kolory poziomów P1–P4 (te same co w app.css)
    const kolory = { 1: '#D62828', 2: '#EE6C00', 3: '#D9A400', 4: '#2F855A' };
    const szary = '#7A8594';
    const niebieski = '#1F5FAD';

    // Symbol statusu obok koloru – pewności nie sugerujemy samym kolorem (rozdz. 2 specyfikacji)
    const symbole = {
        Niezweryfikowane: 'bi-question-lg',
        Potwierdzone: 'bi-people-fill',
        Zweryfikowane: 'bi-patch-check-fill',
        Sporne: 'bi-exclamation-lg',
        Nieaktualne: 'bi-clock-history',
        Rozwiazane: 'bi-check2-all',
        Falszywe: 'bi-x-lg'
    };

    function bezpieczny(tekst) {
        const div = document.createElement('div');
        div.textContent = tekst == null ? '' : String(tekst);
        return div.innerHTML;
    }

    function odlegloscM(lat1, lng1, lat2, lng2) {
        const r = 6371000, rad = Math.PI / 180;
        const dLat = (lat2 - lat1) * rad, dLng = (lng2 - lng1) * rad;
        const a = Math.sin(dLat / 2) ** 2 + Math.cos(lat1 * rad) * Math.cos(lat2 * rad) * Math.sin(dLng / 2) ** 2;
        return r * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
    }

    function dodajKafelki(mapa) {
        L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; OpenStreetMap'
        }).addTo(mapa);
    }

    // ---------- Wygląd stref ----------
    // Kolor = poziom (P1–P4). Linia = status: ciągła (potwierdzone), kreski (niezweryfikowane),
    // kropki (sporne), rzadkie kropki i szary środek (nieaktualne). Zamknięte = szare.
    function stylStrefy(s) {
        const kolor = s.otwarte ? (kolory[s.poziom] || szary) : szary;
        const styl = { color: kolor, fillColor: kolor, weight: 2, opacity: 0.9, fillOpacity: 0.22, dashArray: null };
        switch (s.status) {
            case 'Niezweryfikowane': styl.dashArray = '8 6'; styl.fillOpacity = 0.12; break;
            case 'Sporne': styl.dashArray = '2 7'; styl.fillOpacity = 0.1; styl.weight = 3; break;
            case 'Nieaktualne': styl.dashArray = '1 9'; styl.fillOpacity = 0.06; styl.weight = 3; break;
            case 'Rozwiazane':
            case 'Falszywe': styl.dashArray = '4 8'; styl.fillOpacity = 0.04; styl.opacity = 0.6; break;
        }
        return styl;
    }

    function ikonaStrefy(s) {
        const kolor = s.otwarte ? (kolory[s.poziom] || szary) : szary;
        const klasy = 'znacznik znacznik-' + bezpieczny(s.status) + (s.otwarte && s.poziom === 1 && (s.status === 'Potwierdzone' || s.status === 'Zweryfikowane') ? ' puls' : '');
        return L.divIcon({
            className: 'znacznik-opakowanie',
            html: '<div class="' + klasy + '" style="--kolor:' + kolor + '">' +
                '<i class="bi ' + bezpieczny(s.ikona) + '"></i>' +
                '<span class="znacznik-symbol"><i class="bi ' + (symbole[s.status] || 'bi-question-lg') + '"></i></span></div>',
            iconSize: [34, 34],
            iconAnchor: [17, 17],
            popupAnchor: [0, -16]
        });
    }

    function ikonaPomocy(s) {
        return L.divIcon({
            className: 'znacznik-opakowanie',
            html: '<div class="znacznik-pomocy"><i class="bi ' + bezpieczny(s.ikona) + '"></i></div>',
            iconSize: [30, 30],
            iconAnchor: [15, 15],
            popupAnchor: [0, -14]
        });
    }

    function ikonaObiektu(o) {
        return L.divIcon({
            className: 'znacznik-opakowanie',
            html: '<div class="znacznik-obiektu"><i class="bi ' + bezpieczny(o.ikona) + '"></i></div>',
            iconSize: [24, 24],
            iconAnchor: [12, 12],
            popupAnchor: [0, -10]
        });
    }

    function ikonaOczekujacego() {
        return L.divIcon({
            className: 'znacznik-opakowanie',
            html: '<div class="znacznik-oczekujacy"><i class="bi bi-cloud-arrow-up"></i></div>',
            iconSize: [30, 30],
            iconAnchor: [15, 15],
            popupAnchor: [0, -14]
        });
    }

    function opisStrefy(s) {
        return '<div class="dymek">' +
            '<div class="dymek-gora"><span class="dymek-poziom" style="--kolor:' + (s.otwarte ? (kolory[s.poziom] || szary) : szary) + '">P' + s.poziom + '</span>' +
            '<strong>' + bezpieczny(s.kategoria) + '</strong></div>' +
            '<div class="dymek-status"><i class="bi ' + (symbole[s.status] || '') + '"></i> ' + bezpieczny(s.statusNazwa) + ' · wiarygodność ' + s.pewnosc + '/100</div>' +
            '<div class="dymek-ostrzezenie">' + bezpieczny(s.ostrzezenie) + '</div>' +
            (s.opis ? '<div class="dymek-opis">' + bezpieczny(s.opis) + '</div>' : '') +
            (s.przyblizona ? '<div class="dymek-meta"><i class="bi bi-shield-lock"></i> lokalizacja przybliżona (ok. 200 m)</div>' : '') +
            '<div class="dymek-meta">aktualizacja ' + bezpieczny(s.aktualizacja) + '</div>' +
            '<a href="zgloszenia/' + s.id + '">Szczegóły i ocena</a></div>';
    }

    // Kilka stref w jednym miejscu: najwyższy poziom + lista wszystkich zdarzeń
    function opisWielu(lista) {
        lista.sort(function (a, b) { return (a.otwarte === b.otwarte ? 0 : a.otwarte ? -1 : 1) || a.poziom - b.poziom || b.pewnosc - a.pewnosc; });
        const najwyzszy = lista.find(function (s) { return s.otwarte; }) || lista[0];
        let html = '<div class="dymek"><div class="dymek-gora"><span class="dymek-poziom" style="--kolor:' + (kolory[najwyzszy.poziom] || szary) + '">P' + najwyzszy.poziom + '</span>' +
            '<strong>Tu nakłada się ' + lista.length + ' stref</strong></div>' +
            '<div class="dymek-meta">Najwyższy potencjalny poziom: P' + najwyzszy.poziom + '</div><ul class="dymek-lista">';
        lista.forEach(function (s) {
            html += '<li><a href="zgloszenia/' + s.id + '"><span class="dymek-poziom maly" style="--kolor:' + (s.otwarte ? (kolory[s.poziom] || szary) : szary) + '">P' + s.poziom + '</span> ' +
                bezpieczny(s.kategoria) + '</a> <span class="cichy"><i class="bi ' + (symbole[s.status] || '') + '"></i> ' + bezpieczny(s.statusNazwa) + '</span></li>';
        });
        return html + '</ul></div>';
    }

    function pokazDymekW(m, latlng) {
        const trafione = m.strefy.filter(function (s) {
            return odlegloscM(latlng.lat, latlng.lng, s.lat, s.lng) <= Math.max(s.promien, 25);
        });
        if (trafione.length === 0) return false;
        L.popup({ maxWidth: 300 })
            .setLatLng(latlng)
            .setContent(trafione.length === 1 ? opisStrefy(trafione[0]) : opisWielu(trafione))
            .openOn(m.mapa);
        return true;
    }

    // ---------- Mapa zdarzeń ----------
    function pokazMape(id) {
        usunMape(id);
        const element = document.getElementById(id);
        if (!element || !window.L) return false;

        const mapa = L.map(element, { scrollWheelZoom: false }).setView(centrum, 12);
        dodajKafelki(mapa);
        const m = {
            mapa: mapa,
            warstwaStref: L.layerGroup().addTo(mapa),
            warstwaZnacznikow: L.layerGroup().addTo(mapa),
            warstwaObiektow: L.layerGroup().addTo(mapa),
            warstwaPozycji: L.layerGroup().addTo(mapa),
            warstwaRadaru: L.layerGroup().addTo(mapa),
            strefy: [],
            dopasowano: false,
            podazaj: false
        };
        mapa.on('click', function (e) { pokazDymekW(m, e.latlng); });
        mapy[id] = m;
        return true;
    }

    // strefy: [{ id, lat, lng, promien, poziom, status, statusNazwa, pewnosc, ikona, kategoria, opis, aktualizacja, otwarte, pomoc, przyblizona, ostrzezenie }]
    function ustawDane(id, strefy, obiekty, oczekujace, dopasuj) {
        const m = mapy[id];
        if (!m) return;
        m.strefy = strefy.filter(function (s) { return !s.pomoc; });

        m.warstwaStref.clearLayers();
        m.warstwaZnacznikow.clearLayers();

        // Większe strefy pod spodem, mniejsze na wierzchu – każdą da się kliknąć
        m.strefy.slice().sort(function (a, b) { return b.promien - a.promien; }).forEach(function (s) {
            const kolo = L.circle([s.lat, s.lng], Object.assign({ radius: s.promien, bubblingMouseEvents: false }, stylStrefy(s)));
            kolo.on('click', function (e) { pokazDymekW(m, e.latlng); });
            kolo.addTo(m.warstwaStref);
        });

        strefy.forEach(function (s) {
            const znacznik = L.marker([s.lat, s.lng], {
                icon: s.pomoc ? ikonaPomocy(s) : ikonaStrefy(s),
                zIndexOffset: s.otwarte ? (5 - s.poziom) * 100 : -500,
                keyboard: true,
                title: s.kategoria
            });
            if (s.pomoc) {
                znacznik.bindPopup('<div class="dymek"><strong>' + bezpieczny(s.kategoria) + '</strong>' +
                    (s.opis ? '<div class="dymek-opis">' + bezpieczny(s.opis) + '</div>' : '') +
                    '<div class="dymek-meta">aktualizacja ' + bezpieczny(s.aktualizacja) + '</div>' +
                    '<a href="zgloszenia/' + s.id + '">Szczegóły</a></div>');
            } else {
                znacznik.on('click', function () { pokazDymekW(m, L.latLng(s.lat, s.lng)); });
            }
            znacznik.addTo(m.warstwaZnacznikow);
        });

        (oczekujace || []).forEach(function (o) {
            L.marker([o.lat, o.lng], { icon: ikonaOczekujacego(), zIndexOffset: 900 })
                .bindPopup('<div class="dymek"><strong>' + bezpieczny(o.kategoria) + '</strong>' +
                    '<div class="dymek-meta"><i class="bi bi-cloud-arrow-up"></i> ' + bezpieczny(o.status) + '</div>' +
                    '<div class="dymek-meta">Twoje zgłoszenie – jeszcze nie dotarło na serwer</div></div>')
                .addTo(m.warstwaZnacznikow);
        });

        m.warstwaObiektow.clearLayers();
        (obiekty || []).forEach(function (o) {
            L.marker([o.lat, o.lng], { icon: ikonaObiektu(o), zIndexOffset: -1000, title: o.nazwa })
                .bindPopup('<strong>' + bezpieczny(o.nazwa) + '</strong><br><span class="cichy">' + bezpieczny(o.typ) + '</span>')
                .addTo(m.warstwaObiektow);
        });

        // Za pierwszym razem przybliżamy mapę do otwartych stref
        if ((!m.dopasowano || dopasuj) && strefy.length > 0) {
            const widoczne = strefy.filter(function (s) { return s.otwarte; });
            const lista = widoczne.length > 0 ? widoczne : strefy;
            if (lista.length === 1) {
                const s = lista[0];
                m.mapa.fitBounds(L.latLng(s.lat, s.lng).toBounds(Math.max(400, s.promien * 3)), { maxZoom: 16 });
            } else {
                m.mapa.fitBounds(L.latLngBounds(lista.map(function (s) { return [s.lat, s.lng]; })), { padding: [40, 40], maxZoom: 15 });
            }
            m.dopasowano = true;
        }
    }

    // Twoja pozycja: niebieska kropka, koło dokładności i strzałka kierunku
    function ustawPozycje(id, p, podazaj) {
        const m = mapy[id];
        if (!m) return;
        m.warstwaPozycji.clearLayers();
        if (!p) return;
        if (p.dokladnosc && p.dokladnosc > 15) {
            L.circle([p.lat, p.lng], { radius: p.dokladnosc, color: niebieski, weight: 1, fillOpacity: 0.08, interactive: false }).addTo(m.warstwaPozycji);
        }
        const strzalka = p.kierunek == null ? '' : '<span class="pozycja-kierunek" style="transform: rotate(' + p.kierunek + 'deg)"></span>';
        L.marker([p.lat, p.lng], {
            icon: L.divIcon({
                className: 'znacznik-opakowanie',
                html: '<div class="pozycja' + (p.symulowana ? ' pozycja-symulowana' : '') + '">' + strzalka + '<span class="pozycja-kropka"></span></div>',
                iconSize: [44, 44],
                iconAnchor: [22, 22]
            }),
            zIndexOffset: 2000,
            interactive: false
        }).addTo(m.warstwaPozycji);

        if (podazaj) m.mapa.setView([p.lat, p.lng], Math.max(m.mapa.getZoom(), 15), { animate: true });
    }

    // ---------- Radar rozchodzenia się kryzysu ----------
    // Stożki predykcji (60 min żółty pod spodem, 30 pomarańczowy, 15 czerwony na wierzchu), wektor ruchu,
    // ślad zgłoszeń, z których policzono ruch, i symulowani mieszkańcy (czerwoni = dostali alert).
    const koloryStozkow = { 15: '#E03131', 30: '#F76707', 60: '#F2B300' };
    const wypelnienieStozkow = { 15: 0.26, 30: 0.2, 60: 0.15 };

    function opisZjawiska(z) {
        return '<div class="dymek dymek-radar">' +
            '<div class="dymek-gora"><span class="dymek-poziom" style="--kolor:#E03131"><i class="bi bi-radar"></i></span>' +
            '<strong>' + bezpieczny(z.nazwa) + '</strong>' + (z.symulowane ? ' <span class="radar-demo">DEMO</span>' : '') + '</div>' +
            '<div class="dymek-status">' + bezpieczny(z.predkosc) + ' · kierunek ' + bezpieczny(z.kierunek) + ' · pewność ' + z.pewnosc + '%</div>' +
            '<ul class="dymek-lista radar-uzasadnienie">' + z.uzasadnienie.map(function (t) { return '<li>' + bezpieczny(t) + '</li>'; }).join('') + '</ul>' +
            '<div class="radar-horyzonty">' + z.stozki.map(function (s) {
                return '<span><i style="background:' + koloryStozkow[s.minuty] + '"></i>' + s.minuty + ' min</span>';
            }).join('') + '</div>' +
            '<div class="dymek-meta">Prognoza ze zgłoszeń mieszkańców – nie zastępuje komunikatów służb.</div></div>';
    }

    function ustawRadar(id, dane) {
        const m = mapy[id];
        if (!m) return;
        m.warstwaRadaru.clearLayers();
        const granice = [];

        (dane.zjawiska || []).forEach(function (z) {
            // Od najdłuższego horyzontu – węższe stożki na wierzchu
            z.stozki.slice().sort(function (a, b) { return b.minuty - a.minuty; }).forEach(function (s) {
                const kolor = koloryStozkow[s.minuty] || '#F2B300';
                L.polygon(s.obrys, {
                    color: kolor, weight: 1.5, opacity: 0.85, fillColor: kolor,
                    fillOpacity: wypelnienieStozkow[s.minuty] || 0.15, bubblingMouseEvents: false
                }).bindPopup(opisZjawiska(z), { maxWidth: 320 }).addTo(m.warstwaRadaru);
                s.obrys.forEach(function (p) { granice.push(p); });
            });

            // Ślad: zgłoszenia, z których policzono ruch
            if (z.slad.length > 1) {
                L.polyline(z.slad.map(function (p) { return [p.lat, p.lng]; }),
                    { color: '#343A40', weight: 2, dashArray: '4 6', opacity: 0.9, interactive: false }).addTo(m.warstwaRadaru);
            }
            z.slad.forEach(function (p) {
                L.marker([p.lat, p.lng], {
                    icon: L.divIcon({ className: 'znacznik-opakowanie', html: '<div class="radar-odczyt">' + p.nr + '</div>', iconSize: [22, 22], iconAnchor: [11, 11] }),
                    zIndexOffset: 1500, keyboard: false
                }).bindTooltip(bezpieczny(p.opis), { direction: 'top', offset: [0, -10] }).addTo(m.warstwaRadaru);
            });

            // Wektor ruchu: od czoła teraz do miejsca za 15 min, z grotem obróconym zgodnie z azymutem
            L.polyline([z.czolo, z.wektor], { color: '#1A1D21', weight: 4, opacity: 0.9, interactive: false }).addTo(m.warstwaRadaru);
            L.marker(z.wektor, {
                icon: L.divIcon({
                    className: 'znacznik-opakowanie',
                    html: '<div class="radar-grot" style="transform: rotate(' + z.azymut + 'deg)"></div>',
                    iconSize: [26, 26], iconAnchor: [13, 13]
                }),
                zIndexOffset: 1600, title: z.nazwa + ': ' + z.predkosc + ', kierunek ' + z.kierunek
            }).bindPopup(opisZjawiska(z), { maxWidth: 320 }).addTo(m.warstwaRadaru);
            L.marker(z.czolo, {
                icon: L.divIcon({ className: 'znacznik-opakowanie', html: '<div class="radar-czolo"><i class="bi bi-radar"></i></div>', iconSize: [30, 30], iconAnchor: [15, 15] }),
                zIndexOffset: 1700, title: z.nazwa + ' – czoło teraz'
            }).bindPopup(opisZjawiska(z), { maxWidth: 320 }).addTo(m.warstwaRadaru);
        });

        // Symulowani mieszkańcy: alert dostają wyłącznie osoby w stożku
        (dane.osoby || []).forEach(function (o) {
            L.circleMarker([o.lat, o.lng], {
                radius: o.alert ? 7 : 5, weight: 2, color: '#FFFFFF',
                fillColor: o.alert ? '#E03131' : '#868E96', fillOpacity: 1, bubblingMouseEvents: false
            }).bindTooltip(o.alert ? 'Alert ewakuacyjny: dotrze za ok. ' + o.minuty + ' min' : 'Poza stożkiem – bez alertu', { direction: 'top' })
                .addTo(m.warstwaRadaru);
            granice.push([o.lat, o.lng]);
        });

        if (dane.dopasuj && granice.length > 0) {
            m.mapa.fitBounds(L.latLngBounds(granice), { padding: [30, 30], maxZoom: 15 });
            m.dopasowano = true;
        }
    }

    // ---------- Wybór miejsca w formularzu ----------
    function wybierzMiejsce(id, dotnet, lat, lng) {
        usunMape(id);
        const element = document.getElementById(id);
        if (!element || !window.L) return false;

        const wybrano = lat !== 0 || lng !== 0;
        const mapa = L.map(element).setView(wybrano ? [lat, lng] : centrum, wybrano ? 16 : 12);
        dodajKafelki(mapa);

        const m = { mapa: mapa, znacznik: null, kolo: null };
        if (wybrano) m.znacznik = L.marker([lat, lng]).addTo(mapa);

        // Kliknięcie działa także bez kafelków mapy (offline) – współrzędne i tak są poprawne
        mapa.on('click', function (e) {
            ustawZnacznik(m, e.latlng.lat, e.latlng.lng, null, false);
            dotnet.invokeMethodAsync('UstawMiejsce', e.latlng.lat, e.latlng.lng);
        });

        mapy[id] = m;
        return true;
    }

    function ustawZnacznik(m, lat, lng, dokladnosc, przesun) {
        if (m.znacznik) m.znacznik.setLatLng([lat, lng]);
        else m.znacznik = L.marker([lat, lng]).addTo(m.mapa);
        if (m.kolo) { m.kolo.remove(); m.kolo = null; }
        if (dokladnosc) m.kolo = L.circle([lat, lng], { radius: dokladnosc, color: niebieski, weight: 1, fillOpacity: 0.1, interactive: false }).addTo(m.mapa);
        if (przesun) m.mapa.setView([lat, lng], 16);
    }

    function ustawWybor(id, lat, lng, dokladnosc) {
        const m = mapy[id];
        if (m) ustawZnacznik(m, lat, lng, dokladnosc, true);
    }

    function usunMape(id) {
        if (mapy[id]) {
            mapy[id].mapa.remove();
            delete mapy[id];
        }
    }

    // ---------- GPS (działa też bez internetu) ----------
    function pobierzLokalizacje() {
        return new Promise(function (ok) {
            if (!navigator.geolocation) { ok(null); return; }
            navigator.geolocation.getCurrentPosition(
                function (poz) { ok({ lat: poz.coords.latitude, lng: poz.coords.longitude, dokladnosc: Math.round(poz.coords.accuracy) }); },
                function () { ok(null); },
                { enableHighAccuracy: true, timeout: 10000, maximumAge: 30000 });
        });
    }

    let gpsId = null;
    const gps = {
        start: function (dotnet) {
            if (!navigator.geolocation) return false;
            if (gpsId !== null) navigator.geolocation.clearWatch(gpsId);
            gpsId = navigator.geolocation.watchPosition(function (p) {
                const c = p.coords;
                const kierunek = (c.heading != null && !isNaN(c.heading) && (c.speed || 0) > 0.7) ? c.heading : null;
                dotnet.invokeMethodAsync('UstawPozycje', c.latitude, c.longitude, Math.round(c.accuracy), kierunek);
            }, function (e) {
                dotnet.invokeMethodAsync('BladLokalizacji', e.code);
            }, { enableHighAccuracy: true, maximumAge: 10000, timeout: 30000 });
            return true;
        },
        stop: function () {
            if (gpsId !== null) navigator.geolocation.clearWatch(gpsId);
            gpsId = null;
        }
    };

    // ---------- Alarm: dźwięk, wibracja, powiadomienie systemowe ----------
    let audio = null;
    function sygnal(poziom) {
        try {
            audio = audio || new (window.AudioContext || window.webkitAudioContext)();
            const ile = poziom === 1 ? 3 : poziom === 2 ? 2 : 1;
            for (let i = 0; i < ile; i++) {
                const osc = audio.createOscillator(), wzm = audio.createGain();
                osc.type = 'sine';
                osc.frequency.value = poziom === 1 ? 880 : 660;
                wzm.gain.setValueAtTime(0.0001, audio.currentTime + i * 0.35);
                wzm.gain.exponentialRampToValueAtTime(0.25, audio.currentTime + i * 0.35 + 0.02);
                wzm.gain.exponentialRampToValueAtTime(0.0001, audio.currentTime + i * 0.35 + 0.25);
                osc.connect(wzm).connect(audio.destination);
                osc.start(audio.currentTime + i * 0.35);
                osc.stop(audio.currentTime + i * 0.35 + 0.3);
            }
        } catch (e) { /* przeglądarka zablokowała dźwięk – zostaje baner */ }
    }

    async function alarm(poziom, tytul, tresc, url) {
        try { if (navigator.vibrate) navigator.vibrate(poziom === 1 ? [300, 120, 300, 120, 300] : [200, 100, 200]); } catch (e) { }
        sygnal(poziom);
        await powiadomienieSystemowe(tytul, tresc, url);
    }

    async function powiadomienieSystemowe(tytul, tresc, url) {
        if (!('Notification' in window) || Notification.permission !== 'granted') return false;

        const adres = new URL(url, document.baseURI).href;
        const ikona = new URL('alerto-icon-192.png', document.baseURI).href;
        const opcje = { body: tresc, tag: 'tarcza-' + url, data: { url: adres }, icon: ikona, badge: ikona };
        try {
            const rejestracja = await navigator.serviceWorker?.getRegistration();
            if (rejestracja?.active) {
                await rejestracja.showNotification(tytul, opcje);
                return true;
            }
        } catch { /* Gdy worker jest niedostępny, próbujemy powiadomienia z okna. */ }

        try {
            const powiadomienie = new Notification(tytul, opcje);
            powiadomienie.onclick = () => {
                window.focus();
                window.location.assign(adres);
                powiadomienie.close();
            };
            return true;
        } catch { return false; }
    }

    function stanPowiadomien() {
        return 'Notification' in window ? Notification.permission : 'brak';
    }

    function prosOPowiadomienia() {
        if (!('Notification' in window)) return Promise.resolve('brak');
        return Notification.requestPermission();
    }

    // ---------- Zdjęcia i filmy (IndexedDB) ----------
    const nazwaBazy = 'tarcza-media', magazyn = 'pliki';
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
                const wynik = dzialanie(t.objectStore(magazyn));
                t.oncomplete = function () { ok(wynik && wynik.result); };
                t.onerror = function () { blad(t.error); };
            });
        });
    }
    function noweId() {
        if (window.crypto && crypto.randomUUID) return crypto.randomUUID();
        return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, function (c) {
            const r = Math.random() * 16 | 0;
            return (c === 'x' ? r : (r & 0x3 | 0x8)).toString(16);
        });
    }
    function doBloba(canvas, jakosc) {
        return new Promise(function (ok) { canvas.toBlob(ok, 'image/jpeg', jakosc); });
    }
    function plotno(zrodlo, szer, wys, maks) {
        const skala = Math.min(1, maks / Math.max(szer, wys));
        const c = document.createElement('canvas');
        c.width = Math.round(szer * skala);
        c.height = Math.round(wys * skala);
        c.getContext('2d').drawImage(zrodlo, 0, 0, c.width, c.height);
        return c;
    }

    async function przygotujZdjecie(plik) {
        let obraz;
        try { obraz = await createImageBitmap(plik); }
        catch (e) { return { blad: 'Nie udało się odczytać zdjęcia (nieobsługiwany format).' }; }
        // Ponowne zapisanie jako JPEG usuwa metadane EXIF – w tym współrzędne GPS z aparatu
        let blob = await doBloba(plotno(obraz, obraz.width, obraz.height, 1600), 0.78);
        if (blob.size > 2.5 * 1024 * 1024) blob = await doBloba(plotno(obraz, obraz.width, obraz.height, 1280), 0.65);
        const miniatura = plotno(obraz, obraz.width, obraz.height, 320).toDataURL('image/jpeg', 0.7);
        return { blob: blob, typ: 'Zdjecie', miniatura: miniatura, czasTrwaniaS: null };
    }

    function przygotujFilm(plik) {
        return new Promise(function (ok) {
            if (plik.size > 25 * 1024 * 1024) { ok({ blad: 'Film może mieć najwyżej 25 MB.' }); return; }
            const url = URL.createObjectURL(plik);
            const v = document.createElement('video');
            v.preload = 'metadata';
            v.muted = true;
            v.playsInline = true;
            v.onloadedmetadata = function () {
                if (v.duration > 30.5) { URL.revokeObjectURL(url); ok({ blad: 'Film może trwać najwyżej 30 sekund.' }); return; }
                v.currentTime = Math.min(1, v.duration / 2);
            };
            v.onseeked = function () {
                const miniatura = plotno(v, v.videoWidth, v.videoHeight, 320).toDataURL('image/jpeg', 0.7);
                URL.revokeObjectURL(url);
                ok({ blob: plik, typ: 'Film', miniatura: miniatura, czasTrwaniaS: Math.round(v.duration * 10) / 10 });
            };
            v.onerror = function () { URL.revokeObjectURL(url); ok({ blad: 'Nie udało się odczytać filmu.' }); };
            v.src = url;
        });
    }

    const media = {
        przygotuj: async function (input) {
            const plik = input && input.files && input.files[0];
            if (!plik) return { blad: 'Nie wybrano pliku.' };
            let w;
            if (plik.type.indexOf('image/') === 0) w = await przygotujZdjecie(plik);
            else if (plik.type.indexOf('video/') === 0) w = await przygotujFilm(plik);
            else w = { blad: 'Można dodać tylko zdjęcie albo film.' };
            input.value = '';
            if (w.blad) return w;
            const klucz = noweId();
            await transakcja('readwrite', function (s) { return s.put({ blob: w.blob, nazwa: plik.name, typ: w.typ }, klucz); });
            return { klucz: klucz, typ: w.typ, rozmiarB: w.blob.size, czasTrwaniaS: w.czasTrwaniaS, miniatura: w.miniatura, nazwa: plik.name };
        },
        url: async function (klucz) {
            const r = await transakcja('readonly', function (s) { return s.get(klucz); });
            return r ? URL.createObjectURL(r.blob) : '';
        },
        usun: function (klucz) {
            return transakcja('readwrite', function (s) { return s.delete(klucz); });
        },
        // Wysyłka na serwer (tryb Api): multipart/form-data, pole "plik"
        wyslij: async function (klucz, adres, naglowki) {
            const r = await transakcja('readonly', function (s) { return s.get(klucz); });
            if (!r) return { status: 410, tekst: 'Plik zniknął z pamięci telefonu.' };
            const dane = new FormData();
            dane.append('plik', r.blob, r.nazwa || 'plik');
            try {
                const odp = await fetch(adres, { method: 'POST', body: dane, headers: naglowki || {} });
                return { status: odp.status, tekst: await odp.text() };
            } catch (e) {
                return { status: 0, tekst: '' };
            }
        }
    };

    // ---------- SMS ----------
    // Otwiera aplikację SMS z gotową treścią (działa bez internetu, wystarczy zasięg komórkowy)
    function otworzSms(numer, tresc) {
        window.location.href = 'sms:' + encodeURIComponent(numer) + '?&body=' + encodeURIComponent(tresc);
    }

    function kopiuj(tekst) {
        if (navigator.clipboard && window.isSecureContext) return navigator.clipboard.writeText(tekst).then(function () { return true; }, function () { return false; });
        const t = document.createElement('textarea');
        t.value = tekst;
        document.body.appendChild(t);
        t.select();
        let ok = false;
        try { ok = document.execCommand('copy'); } catch (e) { }
        t.remove();
        return Promise.resolve(ok);
    }

    // ---------- Pamięć przeglądarki ----------
    function zapisz(klucz, wartosc) {
        localStorage.setItem(klucz, wartosc);
    }

    function wczytaj(klucz) {
        return localStorage.getItem(klucz);
    }

    // ---------- Połączenie ----------
    // Powiadamia C# o zmianie online/offline i powrocie do aplikacji. Zwraca stan początkowy.
    function sledzPolaczenie(dotnet) {
        window.addEventListener('online', function () { dotnet.invokeMethodAsync('UstawPolaczenie', true); });
        window.addEventListener('offline', function () { dotnet.invokeMethodAsync('UstawPolaczenie', false); });
        document.addEventListener('visibilitychange', function () { dotnet.invokeMethodAsync('Widocznosc', !document.hidden); });
        // Prośba, żeby przeglądarka nie czyściła kolejki przy braku miejsca
        try { if (navigator.storage && navigator.storage.persist) navigator.storage.persist(); } catch (e) { }
        return navigator.onLine;
    }

    // ---------- Motyw ----------
    function ustawMotyw(motyw) {
        document.documentElement.setAttribute('data-bs-theme', motyw);
        try { localStorage.setItem('tarcza-motyw', motyw); } catch (e) { }
    }

    // Formularz: przewiń do pierwszego brakującego pola (np. "Zaznacz miejsce na mapie").
    // Chwila opóźnienia – Blazor musi najpierw narysować komunikat.
    function przewinDoBledu() {
        setTimeout(function () {
            const blad = document.querySelector('.validation-message, .pasek-brak-miejsca');
            if (!blad) return;
            const cel = blad.closest('section') || blad;
            const plynnie = !window.matchMedia('(prefers-reduced-motion: reduce)').matches;
            cel.scrollIntoView({ behavior: plynnie ? 'smooth' : 'auto', block: 'start' });
        }, 60);
    }

    function pobierzMotyw() {
        return document.documentElement.getAttribute('data-bs-theme') || 'light';
    }

    // ---------- Instalacja aplikacji na telefonie (PWA) ----------
    // Zdarzenie beforeinstallprompt łapie skrypt w index.html (window.tarczaInstalacja).
    const instalacja = {
        // 'zainstalowana' | 'dostepna' (Chrome/Edge/Samsung) | 'ios' (Safari: ręcznie "Do ekranu początkowego") | 'brak'
        stan: function () {
            const s = window.tarczaInstalacja || {};
            const samodzielna = window.matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
            if (samodzielna || s.zainstalowano) return 'zainstalowana';
            if (s.zdarzenie) return 'dostepna';
            const ios = /iphone|ipad|ipod/i.test(navigator.userAgent)
                || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
            return ios ? 'ios' : 'brak';
        },
        obserwuj: function (dotnet) {
            if (!window.tarczaInstalacja) return;
            window.tarczaInstalacja.sluchacze.push(function () {
                dotnet.invokeMethodAsync('ZmianaInstalacji').catch(function () { });
            });
        },
        zainstaluj: async function () {
            const s = window.tarczaInstalacja;
            if (!s || !s.zdarzenie) return 'brak';
            const zdarzenie = s.zdarzenie;
            s.zdarzenie = null;   // prompt() można wywołać tylko raz
            zdarzenie.prompt();
            const wybor = await zdarzenie.userChoice;
            if (wybor.outcome === 'accepted') s.zainstalowano = true;
            return wybor.outcome;
        }
    };

    return {
        pokazMape: pokazMape,
        ustawDane: ustawDane,
        ustawPozycje: ustawPozycje,
        ustawRadar: ustawRadar,
        wybierzMiejsce: wybierzMiejsce,
        ustawWybor: ustawWybor,
        usunMape: usunMape,
        pobierzLokalizacje: pobierzLokalizacje,
        gps: gps,
        alarm: alarm,
        powiadomienieSystemowe: powiadomienieSystemowe,
        stanPowiadomien: stanPowiadomien,
        prosOPowiadomienia: prosOPowiadomienia,
        media: media,
        otworzSms: otworzSms,
        kopiuj: kopiuj,
        zapisz: zapisz,
        wczytaj: wczytaj,
        sledzPolaczenie: sledzPolaczenie,
        ustawMotyw: ustawMotyw,
        pobierzMotyw: pobierzMotyw,
        przewinDoBledu: przewinDoBledu,
        instalacja: instalacja
    };
})();

// Panel "Tryb demo": zamykamy go po wybraniu akcji albo po kliknięciu obok,
// żeby na telefonie nie zasłaniał tego, co pokazujemy (np. alertu).
document.addEventListener('click', function (e) {
    document.querySelectorAll('details.panel-demo[open]').forEach(function (panel) {
        if (!panel.contains(e.target) || e.target.closest('.panel-demo-przycisk')) {
            panel.open = false;
        }
    });
});
