// For development, loaded with the setting "razorHelper": at the mouse, only the unique name "<file>:<line>" of the element under it,
// where it is written in the .razor files (the attribute "data-at", see RazorNames.targets). A box of its own, as drawings (SVG) have no "title".
(() => {
    const box = Object.assign(document.createElement('div'), { className: 'razor-name', hidden: true });
    let silenced = null; // The element whose own tooltip is off, with it.

    function restore() {
        // Unless the page changed it in the meantime.
        if (silenced && silenced.element.getAttribute('title') === '') {
            if (silenced.own === null)
                silenced.element.removeAttribute('title');
            else
                silenced.element.setAttribute('title', silenced.own);
        }
        silenced = null;
        box.hidden = true;
    }

    document.addEventListener('mouseover', e => {
        restore();
        // Elements made by scripts have no name of their own: they get that of the element around them.
        const named = e.target.closest?.('[data-at]');
        if (!named)
            return;
        // An empty "title" also keeps those of the elements around from showing.
        let element = e.target;
        while (!(element instanceof HTMLElement))
            element = element.parentElement;
        silenced = { element, own: element.getAttribute('title') };
        element.setAttribute('title', '');
        box.textContent = named.dataset.at;
        // The box with the large pictures may stay while the mouse moves on within the small one.
        const inPictures = document.querySelector('.hover-photos .razor-at');
        if (inPictures)
            inPictures.textContent = named.dataset.at;
        box.hidden = false;
        move(e);
    });
    function move(e) {
        box.style.left = `${Math.min(e.clientX + 12, innerWidth - box.offsetWidth - 4)}px`;
        box.style.top = `${Math.min(e.clientY + 18, innerHeight - box.offsetHeight - 4)}px`;
    }
    document.addEventListener('mousemove', move);
    document.documentElement.addEventListener('mouseleave', restore);
    document.body.append(box);

    // Also no large hover texts (hover-text.js): only the name is to be seen. The box with the large pictures shows the name itself.
    window.ahnenbaumElementName = () => box.textContent;
    const style = document.createElement('style');
    style.textContent = `.hover-text, body:has(.hover-photos) .razor-name { display: none !important; }
        .hover-photos .razor-at { font: .85rem monospace; }
        .razor-name { position: fixed; z-index: 10000; pointer-events: none; padding: .15rem .45rem; border-radius: 4px; background: #222; color: #fff; font: .85rem monospace; }`;
    document.head.append(style);
})();
