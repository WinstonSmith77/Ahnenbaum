// Switches the look of the UI (Services/UiStyle.cs, gothic.css, rainbow.css) at once and remembers it for a year.
window.ahnenbaumSetStyle = (cookie, style) => {
    document.documentElement.dataset.style = style;
    document.cookie = `${cookie}=${style}; path=/; max-age=31536000; samesite=lax`;
};
