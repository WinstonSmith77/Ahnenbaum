using Ahnenbaum.Web.Data;
using Microsoft.Extensions.Localization;

namespace Ahnenbaum.Web.Components;

public static class PersonEditDisplay
{
    /// <summary>Name and life dates for a dropdown; people not saved yet (negative id) are marked as new.</summary>
    public static string Format(Person p, IStringLocalizer l)
    {
        var text = string.IsNullOrEmpty(p.LifeDates) ? p.FullName : $"{p.FullName} ({p.LifeDates})";
        return p.Id < 0 ? $"{text} – {l["new"]}" : text;
    }
}
