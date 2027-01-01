// For development, loaded with the setting "razorHelper": the tooltip of each element also names the .razor file it is written in.
// The build gives every element an attribute "rz-<name of the file>" (see the project file).
(() => {
    const names = new Map(document.currentScript.dataset.names.split(',').map(name => [`rz-${name.toLowerCase()}`, `${name}.razor`]));
    let shown = null; // The element that has our tooltip, with its own one from before.

    function fileOf(element) {
        // Elements made by scripts have none, and SVG shows no "title": both go up to an HTML element with one.
        for (; element; element = element.parentElement) {
            const attribute = element instanceof HTMLElement && [...element.attributes].find(a => names.has(a.name));
            if (attribute)
                return { element, file: names.get(attribute.name) };
        }
        return null;
    }

    function restore() {
        // Unless the page changed it in the meantime.
        if (shown && shown.element.title === shown.text) {
            if (shown.own === null)
                shown.element.removeAttribute('title');
            else
                shown.element.title = shown.own;
        }
        shown = null;
    }

    document.addEventListener('mouseover', e => {
        restore();
        const found = fileOf(e.target);
        if (!found)
            return;
        const { element, file } = found;
        const own = element.getAttribute('title');
        const above = element.closest('[title]')?.title;
        element.title = above ? `${above}\n${file}` : file;
        shown = { element, own, text: element.title };
    });
    document.documentElement.addEventListener('mouseleave', restore);
})();
