// Links with data-save-as ask where to save their file (browsers with the File System Access API, such as Chrome and Edge).
// In other browsers they stay ordinary downloads, which go where the browser is set to put them.
window.saveAs = {
    // The component told what became of the file (ImportExportMenu.razor).
    listener: null,
    connect(listener) { this.listener = listener; },
    disconnect() { this.listener = null; }
};

document.addEventListener('click', async e => {
    const link = e.target.closest?.('a[data-save-as]');
    if (!link || !window.showSaveFilePicker)
        return;
    e.preventDefault();
    const url = link.href;
    try {
        // The browser remembers the folder last used for this id.
        const file = await window.showSaveFilePicker({ id: 'ahnenbaum', suggestedName: link.download });
        const response = await fetch(url);
        if (!response.ok)
            throw new Error(`HTTP ${response.status}`);
        // An existing file is only replaced once everything has arrived.
        await response.body.pipeTo(await file.createWritable());
        await window.saveAs.listener?.invokeMethodAsync('FileSaved', file.name);
    } catch (error) {
        // AbortError: the dialog was cancelled.
        if (error.name !== 'AbortError')
            await window.saveAs.listener?.invokeMethodAsync('FileNotSaved', error.message);
    }
});
