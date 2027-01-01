// Shows the text in data-hover while the mouse is on an element: larger than the browser's own tooltips, whose size is fixed.
// It appears after a moment at the mouse, with data-hover-at-once without waiting.
// With data-hover-photos (JSON: url and text of each) these pictures appear in a box instead, --grow times as large as the element, below the text as their title;
// large and uncropped with data-hover-large.
(() => {
    const delay = 500, gap = 8;
    let current = null, timer = null, box = null, panel = null, x = 0, y = 0;

    const hide = () => {
        clearTimeout(timer);
        box?.remove();
        panel?.remove();
    };

    const show = () => {
        if (!current?.isConnected || !current.dataset.hover)
            return;
        if (current.dataset.hoverPhotos) {
            showPhotos();
            return;
        }
        box ??= Object.assign(document.createElement('div'), { className: 'hover-text' });
        box.setAttribute('aria-hidden', 'true');
        box.textContent = current.dataset.hover;
        box.style.left = box.style.top = '0';
        document.body.append(box);

        const left = x + gap;
        let top = y + 2.5 * gap;
        const { offsetWidth: width, offsetHeight: height } = box;
        if (top + height > innerHeight - gap) {
            // Above the mouse, so that it never lies under it.
            top = y - height - gap;
        }
        box.style.left = `${Math.max(gap, Math.min(left, innerWidth - width - gap))}px`;
        box.style.top = `${Math.max(gap, Math.min(top, innerHeight - height - gap))}px`;
    };

    // In their order, the first one at the left where the picture is, unless the box has to move to stay in the window.
    // Smaller if they do not fit.
    const showPhotos = () => {
        panel = Object.assign(document.createElement('div'), { className: 'hover-photos' });
        panel.setAttribute('aria-hidden', 'true');
        panel.append(Object.assign(document.createElement('p'), { textContent: current.dataset.hover }));
        // With the setting "razorHelper" also the name of the element (razor-helper.js).
        if (window.ahnenbaumElementName)
            panel.append(Object.assign(document.createElement('p'), { className: 'razor-at', textContent: window.ahnenbaumElementName() }));
        for (const { url, text } of JSON.parse(current.dataset.hoverPhotos)) {
            const figure = document.createElement('figure');
            const caption = document.createElement('figcaption');
            caption.textContent = text;
            figure.append(Object.assign(document.createElement('img'), { src: url, alt: '' }), caption);
            panel.append(figure);
        }
        const large = current.dataset.hoverLarge !== undefined;
        panel.classList.toggle('large', large);
        document.body.append(panel);

        const picture = current.getBoundingClientRect();
        const grow = parseFloat(getComputedStyle(current).getPropertyValue('--grow')) || 1;
        let size = large ? 800 : Math.max(220, picture.width * grow);
        do {
            // Whole pixels: the width of the box below is rounded, and the last picture would not fit into its row.
            panel.style.setProperty('--photo-width', `${Math.floor(size)}px`);
            panel.classList.toggle('small', size < 100);
            size *= .92;
        } while (size > 30 && (panel.offsetHeight > innerHeight - 2 * gap || panel.scrollWidth > panel.clientWidth));
        // In several rows the box would keep its full width, with an empty strip beside the pictures.
        const figures = [...panel.querySelectorAll('figure')];
        const end = Math.max(...figures.map(f => f.offsetLeft + f.offsetWidth));
        panel.style.width = `${Math.ceil(end + figures[0].offsetLeft) + panel.offsetWidth - panel.clientWidth}px`;
        const top = current.classList.contains('grow-up') ? picture.bottom - panel.offsetHeight : picture.top;
        panel.style.left = `${Math.max(gap, Math.min(picture.left, innerWidth - panel.offsetWidth - gap))}px`;
        panel.style.top = `${Math.max(gap, Math.min(top, innerHeight - panel.offsetHeight - gap))}px`;
    };

    document.addEventListener('mouseover', e => {
        const target = e.target.closest?.('[data-hover]') ?? null;
        if (target === current)
            return;
        hide();
        current = target;
        if (target)
            timer = setTimeout(show, target.dataset.hoverAtOnce !== undefined ? 0 : delay);
    });
    document.addEventListener('mousemove', e => { x = e.clientX; y = e.clientY; }, { capture: true, passive: true });
    document.documentElement.addEventListener('mouseleave', () => { hide(); current = null; });
    for (const type of ['mousedown', 'keydown', 'wheel', 'scroll'])
        document.addEventListener(type, hide, { capture: true, passive: true });
})();
