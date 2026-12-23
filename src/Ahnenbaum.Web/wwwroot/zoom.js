// Zoom of the family view's graph; the buttons come from ZoomControls.razor.
// The level lives in CSS variables on <html> (app.css applies them), so Blazor's re-rendering never resets it.
// A tree is fitted into the window when it opens.
(() => {
    const min = 0.25, max = 2.5;
    const steps = [0.25, 0.33, 0.5, 0.67, 0.75, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5];
    const root = document.documentElement;

    const get = kind => parseFloat(root.style.getPropertyValue(`--zoom-${kind}`)) || 1;

    const set = (kind, zoom) => {
        zoom = Math.min(max, Math.max(min, Math.round(zoom * 100) / 100));
        root.style.setProperty(`--zoom-${kind}`, String(zoom));
        root.style.setProperty(`--zoom-${kind}-percent`, String(Math.round(zoom * 100)));
        return zoom;
    };

    const next = (zoom, direction) => direction > 0
        ? steps.find(s => s > zoom + 0.001) ?? max
        : [...steps].reverse().find(s => s < zoom - 0.001) ?? min;

    // Zooms the family graph so that the point at (x, y) of its scroll area stays where it is.
    const zoomFamily = (zoom, x, y) => {
        const area = document.querySelector(".graph-scroll");
        const old = get("family");
        if (!area)
            return set("family", zoom);
        x ??= area.clientWidth / 2;
        y ??= area.clientHeight / 2;
        const pointX = (area.scrollLeft + x) / old, pointY = (area.scrollTop + y) / old;
        zoom = set("family", zoom);
        area.scrollLeft = pointX * zoom - x;
        area.scrollTop = pointY * zoom - y;
    };

    // Fit enlarges small trees too, but only up to this.
    const fitMax = 2;
    // Rounded down, as set() keeps whole percents: rounding up would leave a scroll bar.
    const down = zoom => Math.floor(100 * zoom) / 100;

    // The whole graph in its scroll area. Its size at 100 % is in its style; app.css gives flat ones a minimum height.
    const fitFamily = () => {
        const area = document.querySelector(".graph-scroll");
        const graph = area?.querySelector(".graph");
        const width = parseFloat(graph?.style.width);
        let height = parseFloat(graph?.style.height);
        if (!(width > 0 && height > 0))
            return;
        height = Math.max(height, parseFloat(getComputedStyle(graph).minHeight) || 0);
        set("family", down(Math.min(fitMax, (area.clientWidth - 4) / width, (area.clientHeight - 4) / height)));
        area.scrollLeft = area.scrollTop = 0;
    };

    // Called by ZoomControls.razor when a tree opens, and right here for one that is already in the loaded page.
    window.ahnenbaumFitTree = fitFamily;
    fitFamily();

    document.addEventListener("click", e => {
        const button = e.target.closest?.("[data-zoom]");
        if (!button)
            return;
        switch (button.dataset.zoom) {
            case "in": zoomFamily(next(get("family"), 1)); break;
            case "out": zoomFamily(next(get("family"), -1)); break;
            case "reset": zoomFamily(1); break;
            case "fit": fitFamily(); break;
        }
    });

    // Ctrl or ⌘ with the mouse wheel, and pinching on a trackpad (which the browser reports as Ctrl + wheel).
    document.addEventListener("wheel", e => {
        if (!e.ctrlKey && !e.metaKey)
            return;
        const area = e.target.closest?.(".graph-scroll");
        if (!area)
            return;
        e.preventDefault();
        const zoom = get("family") * Math.exp(-e.deltaY * 0.002);
        const box = area.getBoundingClientRect();
        zoomFamily(zoom, e.clientX - box.left, e.clientY - box.top);
    }, { passive: false });
})();
