window.corridor = (() => {
    const maps = new Map();
    const cacheName = "tarcza-corridor-v1";
    const packUrl = () => new URL("corridor/warsaw.json", document.baseURI).href;
    const kinds = {
        shelter: { label: "Schron", color: "#463b85" },
        hospital: { label: "Szpital", color: "#ad2639" },
        water: { label: "Studnia", color: "#23638e" },
        pharmacy: { label: "Apteka", color: "#27695a" }
    };

    function tooltip(name) {
        const span = document.createElement("span");
        span.textContent = name;
        return span;
    }

    async function readPack() {
        const stored = window.caches && await (await caches.open(cacheName)).match(packUrl());
        const response = stored || await fetch(packUrl());
        if (!response.ok) throw new Error("Pakiet offline jest niedostępny.");
        return response.json();
    }

    async function storePack(pack) {
        if (!window.caches) return false;
        const cache = await caches.open(cacheName);
        await cache.put(packUrl(), new Response(JSON.stringify(pack), {
            headers: { "Content-Type": "application/json" }
        }));
        return offlineReady();
    }

    async function offlineReady() {
        if (!window.caches || !navigator.serviceWorker?.controller) return false;
        const names = await caches.keys();
        for (const name of names.filter(key => key.startsWith("offline-cache-"))) {
            const cache = await caches.open(name);
            const shell = ["index.html", "lib/leaflet/leaflet.js", "js/corridor.js", "corridor/warsaw.json"];
            if ((await Promise.all(shell.map(asset => cache.match(new URL(asset, document.baseURI))))).every(Boolean)) {
                return true;
            }
        }
        return false;
    }

    function mapLayer(pack) {
        return L.geoJSON(pack.map, {
            style: feature => {
                if (feature.properties.kind === "water") return { color: "#72a8c9", weight: 6, opacity: .8 };
                if (feature.properties.kind === "park") return { color: "#98bb9e", fillColor: "#b9d1b3", weight: 1, fillOpacity: .58 };
                return { color: "#9b9ba8", weight: 2, opacity: .72 };
            },
            pointToLayer: (feature, position) => L.marker(position, {
                interactive: false,
                icon: L.divIcon({ className: "corridor-map-label", html: tooltip(feature.properties.name) })
            }),
            onEachFeature: (feature, layer) => {
                if (feature.geometry.type !== "Point") layer.bindTooltip(tooltip(feature.properties.name));
            }
        });
    }

    function show(id, pack, bridge) {
        close(id);
        const element = document.getElementById(id);
        if (!element || !window.L) return false;
        const [west, south, east, north] = pack.bbox;
        const bounds = L.latLngBounds([south, west], [north, east]);
        const map = L.map(element, { preferCanvas: true, minZoom: 10, maxZoom: 18, maxBounds: bounds.pad(.15) });
        map.fitBounds(bounds, { padding: [12, 12] });
        map.attributionControl.setPrefix(false);
        map.attributionControl.addAttribution(pack.demo ? "Schemat demonstracyjny" : tooltip(pack.title).innerHTML);
        L.control.scale({ imperial: false }).addTo(map);

        mapLayer(pack).addTo(map);

        L.geoJSON(pack.poi, {
            pointToLayer: (feature, position) => L.circleMarker(position, {
                radius: 7, fillOpacity: .95, color: "#fff", weight: 2,
                fillColor: kinds[feature.properties.kind]?.color ?? "#405065"
            }),
            onEachFeature: (feature, layer) => layer.bindTooltip(tooltip(feature.properties.name))
        }).addTo(map);

        const state = { map, hazards: L.layerGroup().addTo(map), route: L.layerGroup().addTo(map),
            point: L.layerGroup().addTo(map), lastRoute: "" };
        maps.set(id, state);
        if (bridge) map.on("click", event => bridge.invokeMethodAsync("WybierzPunktMapy", event.latlng.lat, event.latlng.lng));
        return true;
    }

    function update(id, start, end, zones, route) {
        const state = maps.get(id);
        if (!state) return;
        state.point.clearLayers();
        if (start) {
            L.circleMarker([start.lat, start.lon], { radius: 8, color: "#fff", weight: 2, fillColor: "#1d5da5", fillOpacity: 1 })
                .bindTooltip(tooltip("Punkt startu")).addTo(state.point);
        }

        if (end) {
            L.circleMarker([end.lat, end.lon], { radius: 8, color: "#fff", weight: 2, fillColor: "#694ba6", fillOpacity: 1 })
                .bindTooltip(tooltip("Cel")).addTo(state.point);
        }

        state.hazards.clearLayers();
        if (zones) {
            L.geoJSON(zones, {
                style: feature => ({ color: "#b52338", weight: 2, fillOpacity: .22,
                    dashArray: feature.properties.windUnavailable ? "4 6" : null }),
                onEachFeature: (feature, layer) => {
                    const names = { chemical: "Wyciek chemiczny", fire: "Pożar", flood: "Zalany wiadukt", report: "Zgłoszone zagrożenie" };
                    layer.bindTooltip(tooltip(names[feature.properties.kind]));
                }
            }).addTo(state.hazards);
        }

        const key = route ? JSON.stringify(route.coordinates) : "";
        if (key !== state.lastRoute) {
            state.lastRoute = key;
            state.route.clearLayers();
            if (route) {
                const drawn = L.geoJSON(route, { style: { color: "#1d5da5", opacity: .9, weight: 5 } }).addTo(state.route);
                state.map.fitBounds(drawn.getBounds(), { padding: [35, 35], maxZoom: 16 });
            }
        }
    }

    function close(id) {
        const state = maps.get(id);
        if (state) state.map.remove();
        maps.delete(id);
    }

    return { readPack, mapLayer, storePack, offlineReady, show, update, close };
})();