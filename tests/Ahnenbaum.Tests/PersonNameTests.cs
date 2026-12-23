using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Tests;

public class PersonNameTests
{
    [Theory]
    [InlineData(null, "Johann Doe")]
    [InlineData("Georg", "Georg Doe")]
    [InlineData("Wilhelm", "Johann Doe")] // Not one of the names (any more).
    public void The_short_name_has_only_the_main_first_name(string? main, string expected)
    {
        var person = new Person { FirstNames = ["Johann", "Georg"], MainFirstName = main, LastName = new LastName { Name = "Doe" } };

        Assert.Equal(expected, person.ShortName);
        Assert.Equal("Johann Georg Doe", person.FullName);
    }
}
