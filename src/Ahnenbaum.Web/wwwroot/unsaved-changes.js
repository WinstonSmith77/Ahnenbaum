// The browser's own question before the tab is closed or loaded again, while a form has unsaved changes (UnsavedChangesGuard.razor).
(() => {
    const guards = new Set();
    const ask = e => {
        e.preventDefault();
        e.returnValue = true;
    };

    window.ahnenbaumAskBeforeClosing = (id, on) => {
        if (on)
            guards.add(id);
        else
            guards.delete(id);
        // Only while needed: with such a listener some browsers load a page again when going back to it.
        if (guards.size > 0)
            window.addEventListener('beforeunload', ask);
        else
            window.removeEventListener('beforeunload', ask);
    };
})();
