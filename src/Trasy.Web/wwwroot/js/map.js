// Leaflet helpers used by Components/LeafletMap.razor. Leaflet itself is loaded globally in index.html.
const TILE_URL = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png';
const ATTRIBUTION = '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors';

export function init(el, lat, lon, zoom, interactive, dotnet) {
    // The Blazor component may already be gone (navigation during module import); nothing to draw into.
    if (!el || !el.isConnected) return;
    const map = L.map(el, {
        zoomControl: interactive, dragging: interactive, scrollWheelZoom: interactive,
        doubleClickZoom: interactive, boxZoom: interactive, keyboard: interactive, touchZoom: interactive
    }).setView([lat, lon], zoom);
    // 'wire-tiles' mutes the tiles in CSS so the map looks like a wireframe backdrop.
    L.tileLayer(TILE_URL, { maxZoom: 19, attribution: ATTRIBUTION, className: 'wire-tiles' }).addTo(map);
    if (interactive) map.on('click', e => { const p = e.latlng.wrap(); if (Math.abs(p.lat) <= 90) dotnet.invokeMethodAsync('PointClicked', p.lat, p.lng); });
    el._vyletnik = { map, layer: L.layerGroup().addTo(map), dotnet };
}

export function render(el, scene, poisClickable = false) {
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

    // Plain dots first so POIs of the user's chosen categories (coloured) are drawn on top of them.
    const pois = [...scene.pois].sort((a, b) => !!a.color - !!b.color);
    for (const p of pois) {
        const clickable = poisClickable && p.id;
        const tooltip = document.createElement('span');
        tooltip.textContent = clickable ? `${p.label} · kliknutím ${p.chosen ? 'odeberete' : 'vyberete'}` : p.label;
        // Clickable dots are slightly larger so they are easier to hit; chosen-category dots one step larger still.
        const radius = (p.chosen ? (clickable ? 8 : 7) : (clickable ? 6 : 5)) + (p.color ? 2 : 0);
        const style = p.color
            ? { color: p.chosen ? '#17231c' : '#fff', weight: p.chosen ? 3 : 2, fillColor: p.color }
            : { color: '#1f5c3f', weight: 2, fillColor: p.chosen ? '#1f5c3f' : '#fff' };
        const marker = L.circleMarker([p.lat, p.lon], {
            radius, ...style, fillOpacity: 1, bubblingMouseEvents: false
        }).bindTooltip(tooltip);
        if (clickable) marker.on('click', () => dotnet.invokeMethodAsync('PoiClicked', p.id));
        marker.addTo(layer);
    }

    if (scene.start) {
        const icon = L.divIcon({ className: 'start-pin', html: '⚑', iconSize: [28, 28] });
        // Routes start where POIs are densest; with clickable dots the flag must let clicks through to them.
        L.marker([scene.start.lat, scene.start.lon], { icon, interactive: !poisClickable }).bindTooltip('Start').addTo(layer);
        bounds.extend([scene.start.lat, scene.start.lon]);
    }

    // Not animated: leaving the page during the zoom animation removed the map mid-transition and Leaflet
    // then threw "Cannot read properties of undefined (reading '_leaflet_pos')" from _onZoomTransitionEnd.
    if (scene.fit && bounds.isValid()) map.fitBounds(bounds, { padding: [40, 40], maxZoom: routes.length ? 19 : 15, animate: false });
}

export function dispose(el) {
    el._vyletnik?.map.remove();
    delete el._vyletnik;
}

// Location is requested only after an explicit user action. Coordinates stay in the browser until planning.
export function locate() {
    return new Promise(resolve => {
        if (!navigator.geolocation || !window.isSecureContext) {
            resolve({ error: 'Lokalizace vyžaduje HTTPS nebo localhost a podporovaný prohlížeč.' });
            return;
        }
        navigator.geolocation.getCurrentPosition(
            p => resolve({ lat: p.coords.latitude, lon: p.coords.longitude, accuracy: p.coords.accuracy }),
            e => resolve({ error: e.code === 1 ? 'Přístup k poloze byl zamítnut. Povolte jej v prohlížeči nebo vyberte bod na mapě.' : e.code === 3 ? 'Zjišťování polohy trvalo příliš dlouho. Zkuste to znovu.' : 'Polohu se nepodařilo zjistit. Vyberte bod na mapě.' }),
            { enableHighAccuracy: true, timeout: 15000, maximumAge: 0 });
    });
}
