using System.Globalization;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Tests;

public sealed class PersonNameTests : IDisposable
{
    private readonly CultureInfo previous = CultureInfo.CurrentUICulture;

    public PersonNameTests() => CultureInfo.CurrentUICulture = new CultureInfo("en");

    public void Dispose() => CultureInfo.CurrentUICulture = previous;

    [Theory]
    [InlineData(null, "Johann Doe")]
    [InlineData("Georg", "Georg Doe")]
    [InlineData("Wilhelm", "Johann Doe")] // Not one of the names (any more).
    public void The_short_name_has_only_the_main_first_name(string? main, string expected)
    {
        var person = new Person { FirstNames = ["Johann", "Georg"], MainFirstName = main, LastName = new LastName { Name = "Doe" } };

        Assert.Equal(expected, person.ShortName);
        Assert.Equal("Johann Georg Doe", person.FullName);
        Assert.Equal("Johann Georg “Opa” Doe", person.FullNameWith("Opa"));
    }

    [Theory]
    [InlineData(" Opa ", "Doe", "Sven “Opa” Doe")]
    [InlineData("Opa", null, "Sven “Opa”")]
    [InlineData(" ", "Doe", "Sven Doe")]
    [InlineData(null, "Doe", "Sven Doe")]
    public void A_nickname_goes_between_first_and_last_name(string? nickname, string? lastName, string expected)
    {
        var person = new Person { FirstNames = ["Sven"], LastName = lastName is null ? null : new LastName { Name = lastName } };

        Assert.Equal(expected, person.ShortNameWith(nickname));
        Assert.Equal(expected, new Person { FirstNames = ["Sven"], LastName = person.LastName }.FullNameWith(nickname));
    }

    [Theory]
    [InlineData("en", "Sven “Opa” Doe")]
    [InlineData("de", "Sven „Opa“ Doe")]
    [InlineData("da", "Sven “Opa” Doe")]
    public void A_nickname_is_in_the_quotation_marks_of_the_language(string culture, string expected)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(culture);

        Assert.Equal(expected, new Person { FirstNames = ["Sven"], LastName = new LastName { Name = "Doe" } }.ShortNameWith("Opa"));
    }
}
