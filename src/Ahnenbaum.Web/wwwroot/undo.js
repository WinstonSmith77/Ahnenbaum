// Ctrl/⌘ + Z undoes the last saved change, Ctrl + Y or Ctrl/⌘ + Shift + Z makes it again, by the buttons in the title bar.
// In text fields these keys keep their usual meaning.
document.addEventListener('keydown', e => {
    if (!(e.ctrlKey || e.metaKey) || e.altKey || e.repeat)
        return;
    const key = e.key.toLowerCase();
    const undo = key === 'z' && !e.shiftKey;
    const redo = key === 'z' && e.shiftKey || key === 'y' && e.ctrlKey && !e.shiftKey;
    if (!undo && !redo || e.target.closest?.('input:not([type=checkbox]), textarea, select, [contenteditable]'))
        return;
    e.preventDefault();
    document.querySelector(undo ? '.undo-buttons .undo' : '.undo-buttons .redo')?.click();
});
