// Photos dragged from a folder onto the photo box of the person or marriage form (.photo-drop) are handed to its file input,
// as if they had been chosen there. Holding them over the Media tab opens it.
// Next to the box a drop does nothing: the browser would leave the form and show the picture instead.
(() => {
    // Pictures of the page itself can be dragged too, and look like files.
    let internal = false;
    document.addEventListener('dragstart', () => internal = true);
    document.addEventListener('dragend', () => internal = false);

    const box = () => document.querySelector('.photo-drop');
    // The person form also has a box for each marriage: only the one below the mouse.
    const highlight = over => document.querySelectorAll('.photo-drop').forEach(b => b.classList.toggle('drop-over', b === over));
    const concerned = e => !internal && box() && e.dataTransfer?.types.includes('Files');

    document.addEventListener('dragover', e => {
        if (!concerned(e))
            return;
        e.preventDefault();
        const over = e.target.closest?.('.photo-drop');
        e.dataTransfer.dropEffect = over ? 'copy' : 'none';
        highlight(over);
        const tab = e.target.closest?.('#tab-media');
        if (tab?.getAttribute('aria-selected') === 'false')
            tab.click();
    });

    // Out of the window.
    document.addEventListener('dragleave', e => {
        if (!e.relatedTarget)
            highlight(null);
    });

    document.addEventListener('drop', e => {
        if (!concerned(e))
            return;
        e.preventDefault();
        highlight(null);
        const input = e.target.closest?.('.photo-drop')?.querySelector('input[type=file]');
        // Disabled: the photos chosen or dropped before are still being read.
        if (!input || input.disabled)
            return;
        const files = new DataTransfer();
        for (const item of e.dataTransfer.items) {
            // Folders look like files, but cannot be read.
            const file = item.kind === 'file' && !item.webkitGetAsEntry?.()?.isDirectory ? item.getAsFile() : null;
            if (file)
                files.items.add(file);
        }
        if (files.files.length === 0)
            return;
        input.files = files.files;
        input.dispatchEvent(new Event('change', { bubbles: true }));
        // PhotoInput.razor makes a new input once it has read the files.
        input.disabled = true;
    });
})();
