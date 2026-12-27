// The person cards in the family tree (.card-box) carry data-edit-url: a double click opens that page (the edit form),
// a single click flips the card (data-flipped, see app.css), but only once it is clear that no second click follows.
// Blazor does not know data-flipped, so rendering again leaves it alone.
(() => {
    const delay = 250, flipTime = 400;
    let pending = null;

    const go = url => window.Blazor ? Blazor.navigateTo(url) : location.assign(url);
    const cancel = () => { clearTimeout(pending); pending = null; };
    const boxOf = e => e.target.closest?.(".card-box[data-edit-url]");

    const flip = (box, keyboard) => {
        const flipped = box.toggleAttribute("data-flipped");
        // The side with the focus disappears; whoever uses the keyboard goes on at the other one, once it is visible.
        if (keyboard)
            setTimeout(() => box.querySelector(flipped ? ".card-actions a" : ".graph-card")?.focus(), flipTime + 50);
    };

    document.addEventListener("click", e => {
        const box = boxOf(e);
        // Clicks with modifier keys (new tab, new window) work as usual.
        if (!box || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey)
            return;

        const link = e.target.closest(".card-actions a");
        if (link) {
            // The family is drawn around another person: all cards show their front again.
            if (link.dataset.showFamily !== undefined)
                document.querySelectorAll(".card-box[data-flipped]").forEach(b => b.removeAttribute("data-flipped"));
            return;
        }

        e.preventDefault();
        e.stopPropagation();
        cancel();
        const keyboard = e.detail === 0;
        if (keyboard || e.target.closest(".card-actions button"))
            flip(box, keyboard);
        else if (e.detail === 1)
            pending = setTimeout(() => { pending = null; flip(box, false); }, delay);
    }, true);

    document.addEventListener("dblclick", e => {
        const box = boxOf(e);
        if (!box || e.target.closest(".card-actions"))
            return;
        e.preventDefault();
        cancel();
        go(new URL(box.dataset.editUrl, document.baseURI).href);
    }, true);
})();
