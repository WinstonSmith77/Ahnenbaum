// Moves the family tree with the mouse: press anywhere on it, also on a card, and drag. Only while it is larger than its window.
// Touch screens scroll by themselves. A short movement still counts as a click, a longer one never does.
(() => {
    const threshold = 5;
    let pan = null;

    const canPan = area => area.scrollWidth > area.clientWidth || area.scrollHeight > area.clientHeight;

    const end = () => {
        pan?.area.classList.remove("panning");
        pan = null;
    };

    document.addEventListener("pointerdown", e => {
        end();
        const area = e.target.closest?.(".graph-scroll");
        if (!area || e.pointerType !== "mouse" || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey || !canPan(area))
            return;
        // Not on the scroll bars.
        const box = area.getBoundingClientRect();
        if (e.clientX - box.left - area.clientLeft >= area.clientWidth || e.clientY - box.top - area.clientTop >= area.clientHeight)
            return;
        pan = { area, x: e.clientX, y: e.clientY, left: area.scrollLeft, top: area.scrollTop, moved: false };
    });

    document.addEventListener("pointermove", e => {
        if (!pan) {
            const area = e.target.closest?.(".graph-scroll");
            area?.classList.toggle("can-pan", canPan(area));
            return;
        }
        // The button was released where the page did not see it, or the tree is gone.
        if (!(e.buttons & 1) || !pan.area.isConnected) {
            end();
            return;
        }
        const x = e.clientX - pan.x, y = e.clientY - pan.y;
        if (!pan.moved) {
            if (Math.hypot(x, y) < threshold)
                return;
            pan.moved = true;
            pan.area.classList.add("panning");
            // Goes on outside the tree and the window.
            pan.area.setPointerCapture(e.pointerId);
        }
        pan.area.scrollLeft = pan.left - x;
        pan.area.scrollTop = pan.top - y;
    });

    document.addEventListener("pointerup", () => {
        if (pan?.moved) {
            // The click that follows at once must not open the person under the mouse. On window, so before tree-clicks.js.
            const stop = e => { e.preventDefault(); e.stopPropagation(); };
            window.addEventListener("click", stop, { capture: true, once: true });
            setTimeout(() => window.removeEventListener("click", stop, { capture: true }));
        }
        end();
    });
    document.addEventListener("pointercancel", end);

    // Neither drag the link or picture of a card, nor select text.
    for (const type of ["dragstart", "selectstart"])
        document.addEventListener(type, e => { if (pan) e.preventDefault(); });
})();
