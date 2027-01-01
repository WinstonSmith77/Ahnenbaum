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
    let file = null;
    try {
        // The browser remembers the folder last used for this id.
        file = await window.showSaveFilePicker({ id: 'ahnenbaum', suggestedName: link.download });
        await window.saveAs.listener?.invokeMethodAsync('FileSaving', file.name);
        const response = await fetch(url);
        if (!response.ok)
            throw new Error(`HTTP ${response.status}`);
        // An existing file is only replaced once everything has arrived.
        await response.body.pipeTo(await file.createWritable());
        await window.saveAs.listener?.invokeMethodAsync('FileSaved', file.name);
    } catch (error) {
        // The dialog creates a new file at once, still empty. An existing one keeps its contents and stays.
        try {
            if (file && (await file.getFile()).size === 0)
                await file.remove();
        } catch {
            // It only stays there empty.
        }
        // AbortError without a file: the dialog was cancelled.
        if (error.name !== 'AbortError' || file)
            await window.saveAs.listener?.invokeMethodAsync('FileNotSaved', error.message);
    }
});
