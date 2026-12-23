// Keeps the checkboxes of the family view (Services/FamilyViewOptions.cs) until the browser is closed,
// so that they survive loading the page again, e.g. after changing the language.
window.ahnenbaumSaveFamilyOptions = (name, value) => {
    document.cookie = `${name}=${value}; path=/; samesite=lax`;
};
