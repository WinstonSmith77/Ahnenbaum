// Shows the text in data-hover while the mouse is on an element: larger than the browser's own tooltips, whose size is fixed.
// With data-hover-below it appears at once, right below the picture inside, which grows by --grow; else after a moment at the mouse.
(() => {
    const delay = 500, gap = 8;
    let current = null, timer = null, box = null, x = 0, y = 0;

    const hide = () => {
        clearTimeout(timer);
        box?.remove();
    };

    const show = () => {
        if (!current?.isConnected || !current.dataset.hover)
            return;
        box ??= Object.assign(document.createElement('div'), { className: 'hover-text' });
        box.setAttribute('aria-hidden', 'true');
        box.textContent = current.dataset.hover;
        box.style.left = box.style.top = '0';
        document.body.append(box);

        let left = x + gap, top = y + 2.5 * gap;
        const { offsetWidth: width, offsetHeight: height } = box;
        if (current.dataset.hoverBelow !== undefined) {
            const picture = current.getBoundingClientRect();
            const grow = parseFloat(getComputedStyle(current).getPropertyValue('--grow')) || 1;
            left = picture.left;
            top = current.classList.contains('grow-up') ? picture.bottom : picture.top + picture.height * grow;
        } else if (top + height > innerHeight - gap) {
            // Above the mouse, so that it never lies under it.
            top = y - height - gap;
        }
        box.style.left = `${Math.max(gap, Math.min(left, innerWidth - width - gap))}px`;
        box.style.top = `${Math.max(gap, Math.min(top, innerHeight - height - gap))}px`;
    };

    document.addEventListener('mouseover', e => {
        const target = e.target.closest?.('[data-hover]') ?? null;
        if (target === current)
            return;
        hide();
        current = target;
        if (target)
            timer = setTimeout(show, target.dataset.hoverBelow !== undefined ? 0 : delay);
    });
    document.addEventListener('mousemove', e => { x = e.clientX; y = e.clientY; }, { capture: true, passive: true });
    document.documentElement.addEventListener('mouseleave', () => { hide(); current = null; });
    for (const type of ['mousedown', 'keydown', 'wheel', 'scroll'])
        document.addEventListener(type, hide, { capture: true, passive: true });
})();
