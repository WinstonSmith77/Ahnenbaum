// Draws the map of FamilyMap.razor with Leaflet: a marker per place of birth with the number of people, who are listed after a click,
// and arrows from the places of the parents to those of their children. All texts are put in as text, never as HTML.
(() => {
    const maps = new WeakMap();

    const element = (tag, className, text) => Object.assign(document.createElement(tag), { className, textContent: text ?? '' });

    const create = (box, data) => {
        const map = L.map(box, { zoomControl: false, worldCopyJump: true }).setView([51, 10], 5);
        L.control.zoom({ zoomInTitle: data.zoomIn, zoomOutTitle: data.zoomOut }).addTo(map);
        L.tileLayer(data.tiles, {
            maxZoom: 19,
            attribution: '© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap</a>',
        }).addTo(map);
        const state = { map, drawn: L.layerGroup().addTo(map), placing: false, dotnet: null };
        map.on('click', e => {
            if (!state.placing)
                return;
            const { lat, lng } = e.latlng.wrap();
            state.dotnet.invokeMethodAsync('PlacedAsync', lat, lng);
        });
        // The space for the map changes with the window and the texts below it.
        state.observer = new ResizeObserver(() => map.invalidateSize());
        state.observer.observe(box);
        maps.set(box, state);
        return state;
    };

    // Who was born there, each a link that puts them in the middle.
    const popup = place => {
        const box = element('div', 'map-popup');
        box.append(element('strong', '', place.name));
        const list = element('ul', '');
        for (const person of place.people) {
            const item = element('li', person.root ? 'root' : '');
            const link = element('a', '', person.name);
            link.href = `family/${person.id}`;
            link.addEventListener('click', e => {
                // Leaflet keeps clicks from the page, so Blazor would not see this one and the page would be loaded anew.
                if (!window.Blazor || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey)
                    return;
                e.preventDefault();
                Blazor.navigateTo(link.href);
            });
            item.append(link);
            for (const text of [person.dates, person.relation])
                if (text)
                    item.append(element('span', 'muted', text));
            list.append(item);
        }
        box.append(list);
        return box;
    };

    // A curve, so that the ways there and back lie side by side. Computed at a fixed zoom: the shape on the map is the same at each.
    const curve = (map, from, to) => {
        const zoom = 10;
        const [a, b] = [map.project(from, zoom), map.project(to, zoom)];
        const way = b.subtract(a);
        const bend = a.add(b).divideBy(2).add(L.point(way.y, -way.x).multiplyBy(.2));
        const at = t => a.multiplyBy((1 - t) ** 2).add(bend.multiplyBy(2 * t * (1 - t))).add(b.multiplyBy(t ** 2));
        return {
            points: Array.from({ length: 33 }, (_, i) => map.unproject(at(i / 32), zoom)),
            // In the middle the curve runs parallel to the straight line.
            middle: map.unproject(at(.5), zoom),
            angle: Math.atan2(way.y, way.x) * 180 / Math.PI,
        };
    };

    window.ahnenbaumShowMap = (box, dotnet, data) => {
        const state = maps.get(box) ?? create(box, data);
        const { map, drawn } = state;
        state.dotnet = dotnet;
        drawn.clearLayers();

        const positions = new Map(data.places.map(p => [p.name, L.latLng(p.latitude, p.longitude)]));
        for (const move of data.moves) {
            const [from, to] = [positions.get(move.from), positions.get(move.to)];
            if (from.equals(to))
                continue;
            const { points, middle, angle } = curve(map, from, to);
            const text = () => {
                const tip = element('div', '');
                tip.append(element('strong', '', `${move.from} → ${move.to}`), ...move.texts.map(t => element('div', '', t)));
                return tip;
            };
            L.polyline(points, { className: 'map-move', weight: Math.min(3 + move.texts.length, 8) }).bindTooltip(text, { sticky: true }).addTo(drawn);
            const arrow = element('div', 'map-arrow');
            arrow.style.transform = `rotate(${angle}deg)`;
            L.marker(middle, { icon: L.divIcon({ className: '', html: arrow, iconSize: [16, 16] }), keyboard: false }).bindTooltip(text).addTo(drawn);
        }

        for (const place of data.places) {
            const root = place.people.some(p => p.root);
            const icon = L.divIcon({ className: `map-place${root ? ' root' : ''}`, html: element('span', '', String(place.people.length)), iconSize: [30, 30] });
            const marker = L.marker(positions.get(place.name), { icon, title: place.name, riseOnHover: true }).addTo(drawn);
            marker.bindPopup(() => popup(place), { maxHeight: 260 });
            // While a place is put on the map, a click on another one counts as a click on the map.
            marker.on('click', e => {
                if (state.placing) {
                    marker.closePopup();
                    map.fire('click', { latlng: e.latlng });
                }
            });
        }

        if (data.fit && positions.size > 0)
            map.fitBounds(L.latLngBounds([...positions.values()]), { padding: [50, 50], maxZoom: 10, animate: false });
    };

    window.ahnenbaumPlaceOnMap = (box, placing) => {
        const state = maps.get(box);
        if (!state)
            return;
        state.placing = placing;
        if (placing)
            state.map.closePopup();
    };
})();
