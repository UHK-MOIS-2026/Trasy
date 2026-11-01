// Leaflet helpers used by Components/LeafletMap.razor. Leaflet itself is loaded globally in index.html.
const TILE_URL = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png';
const ATTRIBUTION = '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors';

export function init(el, lat, lon, zoom, interactive, dotnet) {
    const map = L.map(el, {
        zoomControl: interactive, dragging: interactive, scrollWheelZoom: interactive,
        doubleClickZoom: interactive, boxZoom: interactive, keyboard: interactive, touchZoom: interactive
    }).setView([lat, lon], zoom);
    // 'wire-tiles' mutes the tiles in CSS so the map looks like a wireframe backdrop.
    L.tileLayer(TILE_URL, { maxZoom: 19, attribution: ATTRIBUTION, className: 'wire-tiles' }).addTo(map);
    el._vyletnik = { map, layer: L.layerGroup().addTo(map), dotnet };
}

export function render(el, scene) {
    const state = el._vyletnik;
    if (!state) return;
    const { map, layer, dotnet } = state;
    map.invalidateSize();
    layer.clearLayers();
    const bounds = L.latLngBounds([]);

    // Inactive routes first so the active one is drawn on top.
    const routes = [...scene.routes].sort((a, b) => a.active - b.active);
    for (const r of routes) {
        const latlngs = r.coordinates.map(([lon, lat]) => [lat, lon]); // GeoJSON is [lon, lat], Leaflet [lat, lon]
        if (r.active) L.polyline(latlngs, { color: '#fff', weight: 9, opacity: 0.9 }).addTo(layer);
        L.polyline(latlngs, {
            color: r.color, weight: r.active ? 5 : 3, opacity: r.active ? 1 : 0.6, dashArray: r.active ? null : '6 6'
        }).on('click', () => dotnet.invokeMethodAsync('RouteClicked', r.index)).addTo(layer);
        latlngs.forEach(p => bounds.extend(p));
    }

    for (const p of scene.pois) {
        L.circleMarker([p.lat, p.lon], {
            radius: p.chosen ? 7 : 5, color: '#1f5c3f', weight: 2, fillColor: p.chosen ? '#1f5c3f' : '#fff', fillOpacity: 1
        }).bindTooltip(p.label).addTo(layer);
    }

    if (scene.start) {
        const icon = L.divIcon({ className: 'start-pin', html: '⚑', iconSize: [28, 28] });
        L.marker([scene.start.lat, scene.start.lon], { icon }).bindTooltip('Start').addTo(layer);
        bounds.extend([scene.start.lat, scene.start.lon]);
    }

    if (scene.fit && bounds.isValid()) map.fitBounds(bounds, { padding: [40, 40] });
}

export function dispose(el) {
    el._vyletnik?.map.remove();
    delete el._vyletnik;
}
