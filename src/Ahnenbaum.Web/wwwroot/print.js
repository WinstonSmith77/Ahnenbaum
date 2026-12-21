// Prints the family view: the graph is scaled to fit the width of a landscape page,
// and the miniature photos are loaded first (they are loaded lazily on screen).
(() => {
    // The printable width of a landscape page with 1 cm margins, in CSS pixels; Letter is the narrower of A4 and Letter.
    const pageWidth = (11 * 96) - 2 * (96 / 2.54);

    const fit = () => {
        const graph = document.querySelector(".graph");
        if (!graph)
            return;
        const width = graph.scrollWidth || graph.offsetWidth;
        graph.style.setProperty("--print-scale", String(Math.min(1, pageWidth / width)));
    };

    const reset = () => document.querySelector(".graph")?.style.removeProperty("--print-scale");

    window.ahnenbaumPrintFamily = async () => {
        const photos = [...document.querySelectorAll(".graph img")];
        photos.forEach(img => img.loading = "eager");
        await Promise.all(photos.map(img => img.complete ? null : new Promise(done => { img.onload = img.onerror = done; })));
        window.print();
    };

    // Also for the browser's own Print command.
    window.addEventListener("beforeprint", fit);
    window.addEventListener("afterprint", reset);
})();
