// Escape cancels an edit form, like its Cancel button (marked data-cancel): first an inline "+ New person…" form
// the focus is in, otherwise the page's form, which still asks before unsaved changes are lost.
document.addEventListener('keydown', e => {
    if (e.key !== 'Escape' || e.repeat || e.defaultPrevented || e.ctrlKey || e.metaKey || e.altKey || e.shiftKey)
        return;
    const inline = e.target.closest?.('.new-person');
    const cancel = inline ? inline.querySelector('[data-cancel]') : document.querySelector('[data-cancel]');
    if (!cancel)
        return;
    e.preventDefault();
    // Text fields report their value when they lose the focus: without this, what was just typed
    // would not count as a change, and the form would close without asking.
    document.activeElement?.blur?.();
    cancel.click();
});
