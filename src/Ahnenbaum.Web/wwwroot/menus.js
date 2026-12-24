// Drop-down menus are <details class="menu">, which open by themselves.
// This closes them on a click elsewhere or on one of their entries, and with Escape.
document.addEventListener('click', e => {
    for (const menu of document.querySelectorAll('details.menu[open]')) {
        const entry = e.target.closest('.menu-items a, .menu-items button');
        if (entry || !menu.contains(e.target))
            menu.open = false;
    }
});

document.addEventListener('keydown', e => {
    if (e.key !== 'Escape')
        return;
    for (const menu of document.querySelectorAll('details.menu[open]')) {
        menu.open = false;
        menu.querySelector('summary').focus();
        // Only the menu closes, not also the form behind it (cancel.js).
        e.preventDefault();
    }
});
