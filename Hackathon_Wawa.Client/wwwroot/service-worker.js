// In development, always fetch from the network and do not enable offline support.
// This is because caching would make development more difficult (changes would not
// be reflected on the first load after each change).
self.addEventListener('fetch', () => { });

// TARCZA: kliknięcie powiadomienia (np. alertu zbliżeniowego) otwiera kartę zdarzenia w aplikacji
self.addEventListener('notificationclick', event => {
    event.notification.close();
    const adres = (event.notification.data && event.notification.data.url) || './';
    const url = new URL(adres, self.registration.scope).href;
    event.waitUntil(self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(okna => {
        for (const okno of okna) {
            if ('focus' in okno) {
                return okno.focus().then(o => (o && 'navigate' in o) ? o.navigate(url).catch(() => o) : o);
            }
        }
        return self.clients.openWindow(url);
    }));
});

// TARCZA: powiadomienia push z serwera, gdy aplikacja jest zamknięta.
// Wysyła je backend przez Web Push (klucze VAPID).
// Oczekiwany JSON: { "tytul": "...", "tresc": "...", "url": "zgloszenia/12", "tag": "zdarzenie-12" }
self.addEventListener('push', event => {
    let dane = {};
    try {
        dane = event.data ? event.data.json() : {};
    } catch (e) {
        dane = { tresc: event.data ? event.data.text() : '' };
    }
    event.waitUntil(self.registration.showNotification(dane.tytul || 'Alerto – ostrzeżenie', {
        body: dane.tresc || '',
        tag: dane.tag || 'tarcza',
        data: { url: dane.url || './' },
        icon: 'alerto-icon-192.png',
        badge: 'alerto-icon-192.png'
    }));
});
