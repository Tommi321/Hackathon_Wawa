// Caution! Be sure you understand the caveats before publishing an application with
// offline support. See https://aka.ms/blazor-offline-considerations

self.importScripts('./service-worker-assets.js');
self.addEventListener('install', event => event.waitUntil(onInstall(event)));
self.addEventListener('activate', event => event.waitUntil(onActivate(event)));
self.addEventListener('fetch', event => event.respondWith(onFetch(event)));
self.addEventListener('message', event => {
    if (event.data?.type === 'ACTIVATE_UPDATE') event.waitUntil(self.skipWaiting());
});

const cacheNamePrefix = 'offline-cache-';
const cacheName = `${cacheNamePrefix}${self.assetsManifest.version}`;
const offlineAssetsInclude = [ /\.dll$/, /\.pdb$/, /\.wasm/, /\.html/, /\.js$/, /\.json$/, /\.css$/, /\.woff2?$/, /\.png$/, /\.jpe?g$/, /\.gif$/, /\.ico$/, /\.blat$/, /\.dat$/, /\.webmanifest$/ ];
const offlineAssetsExclude = [ /^service-worker\.js$/ ];

// Replace with your base path if you are hosting on a subfolder. Ensure there is a trailing '/'.
const base = "/";
const baseUrl = new URL(base, self.origin);
const manifestUrlList = self.assetsManifest.assets.map(asset => new URL(asset.url, baseUrl).href);

async function onInstall(event) {
    console.info('Service worker: Install');

    // Fetch and cache all matching items from the assets manifest
    const assetsRequests = self.assetsManifest.assets
        .filter(asset => offlineAssetsInclude.some(pattern => pattern.test(asset.url)))
        .filter(asset => !offlineAssetsExclude.some(pattern => pattern.test(asset.url)))
        .map(asset => new Request(asset.url, { integrity: asset.hash, cache: 'no-cache' }));
    await caches.open(cacheName).then(cache => cache.addAll(assetsRequests));
}

async function onActivate(event) {
    console.info('Service worker: Activate');

    // Delete unused caches
    const cacheKeys = await caches.keys();
    await Promise.all(cacheKeys
        .filter(key => key.startsWith(cacheNamePrefix) && key !== cacheName)
        .map(key => caches.delete(key)));
    await self.clients.claim();
}

// TARCZA: rzeczy z internetu (ikony, mapy Leaflet, czcionki, kafelki mapy) zapisujemy
// przy pierwszym użyciu, żeby po utracie zasięgu aplikacja dalej wyglądała i działała.
const zewnetrzneHosty = ['cdn.jsdelivr.net', 'unpkg.com', 'fonts.googleapis.com', 'fonts.gstatic.com', 'tile.openstreetmap.org'];
const cacheZewnetrzny = 'tarcza-zewnetrzne';

async function zZewnetrznegoCache(request) {
    const cache = await caches.open(cacheZewnetrzny);
    const zapisane = await cache.match(request);
    if (zapisane) return zapisane;
    try {
        const odpowiedz = await fetch(request);
        if (odpowiedz.ok || odpowiedz.type === 'opaque') {
            cache.put(request, odpowiedz.clone());
        }
        return odpowiedz;
    } catch (e) {
        return Response.error();
    }
}

async function onFetch(event) {
    const url = new URL(event.request.url);
    if (event.request.method === 'GET' && zewnetrzneHosty.some(h => url.hostname === h || url.hostname.endsWith('.' + h))) {
        return zZewnetrznegoCache(event.request);
    }

    if (url.origin === self.location.origin && /^\/(api|uploads|scalar|openapi)(\/|$)/.test(url.pathname)) {
        return fetch(event.request);
    }

    let cachedResponse = null;
    if (event.request.method === 'GET') {
        // For all navigation requests, try to serve index.html from cache,
        // unless that request is for an offline resource.
        // If you need some URLs to be server-rendered, edit the following check to exclude those URLs
        const shouldServeIndexHtml = event.request.mode === 'navigate'
            && !manifestUrlList.some(url => url === event.request.url);

        const request = shouldServeIndexHtml ? 'index.html' : event.request;
        const cache = await caches.open(cacheName);
        cachedResponse = await cache.match(request);
    }

    if (cachedResponse && cachedResponse.redirected) {
        const clonedResponse = cachedResponse.clone();
        cachedResponse = new Response(clonedResponse.body, {
            headers: clonedResponse.headers,
            status: clonedResponse.status,
            statusText: clonedResponse.statusText
        });
    }

    return cachedResponse || fetch(event.request);
}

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
