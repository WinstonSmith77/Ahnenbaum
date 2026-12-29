// Person cards and marriage rings in the tree carry data-edit-url: a double click opens that page (the edit form),
// a single click on a card follows the link as before, but only once it is clear that no second click follows.
(() => {
    const delay = 250;
    let pending = null;

    const go = url => window.Blazor ? Blazor.navigateTo(url) : location.assign(url);
    const cancel = () => { clearTimeout(pending); pending = null; };

    document.addEventListener("click", e => {
        const card = e.target.closest?.("a[data-edit-url]");
        // Clicks with modifier keys (new tab, new window) and the keyboard (detail 0) work as usual.
        if (!card || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey || e.detail === 0)
            return;

        e.preventDefault();
        e.stopPropagation();
        cancel();
        if (e.detail === 1)
            pending = setTimeout(() => { pending = null; go(card.href); }, delay);
    }, true);

    document.addEventListener("dblclick", e => {
        const target = e.target.closest?.("[data-edit-url]");
        if (!target)
            return;
        e.preventDefault();
        cancel();
        go(new URL(target.dataset.editUrl, document.baseURI).href);
    }, true);
})();
