// Draws the map of FamilyMap.razor with Leaflet: a marker per place with the number of births, marriages and deaths, which are listed after a click.
// All texts are put in as text, never as HTML.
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
        // The space for the map changes with the window and the texts below it. Without its page it is gone, and the map listens no more.
        state.observer = new ResizeObserver(() => {
            if (box.isConnected) {
                map.invalidateSize();
                return;
            }
            state.observer.disconnect();
            maps.delete(box);
            map.remove();
        });
        state.observer.observe(box);
        maps.set(box, state);
        return state;
    };

    // A link to the page of the person.
    const personLink = person => {
        const link = element('a', '', person.name);
        link.href = `person/${person.id}`;
        link.addEventListener('click', e => {
            // Leaflet keeps clicks from the page, so Blazor would not see this one and the page would be loaded anew.
            if (!window.Blazor || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey)
                return;
            e.preventDefault();
            Blazor.navigateTo(link.href);
        });
        return link;
    };

    // Who was born, married or died there, and when.
    const popup = place => {
        const box = element('div', 'map-popup');
        box.append(element('strong', '', place.name));
        const list = element('ul', '');
        for (const event of place.events) {
            const item = element('li', '');
            event.people.forEach((person, i) => {
                item.append(i > 0 ? ' & ' : '', personLink(person));
            });
            item.append(element('div', 'muted', event.text));
            list.append(item);
        }
        box.append(list);
        return box;
    };

    window.ahnenbaumShowMap = (box, dotnet, data) => {
        const state = maps.get(box) ?? create(box, data);
        const { map, drawn } = state;
        state.dotnet = dotnet;
        drawn.clearLayers();

        const positions = new Map(data.places.map(p => [p.name, L.latLng(p.latitude, p.longitude)]));
        for (const place of data.places) {
            const icon = L.divIcon({ className: 'map-place', html: element('span', '', String(place.events.length)), iconSize: [30, 30] });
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
