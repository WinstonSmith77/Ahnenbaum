using System.Globalization;
using Ahnenbaum.Web.Data;

namespace Ahnenbaum.Tests;

public class GenealogyDateTests
{
    [Theory]
    [InlineData("12 Mar 1850", "12 MAR 1850")]
    [InlineData("12. März 1850", "12 MAR 1850")]
    [InlineData("12.3.1850", "12 MAR 1850")]
    [InlineData("1850-03-12", "12 MAR 1850")]
    [InlineData("March 1850", "MAR 1850")]
    [InlineData(" 1850 ", "1850")]
    [InlineData("about 1850", "ABT 1850")]
    [InlineData("um 1850", "ABT 1850")]
    [InlineData("vor 1850", "BEF 1850")]
    [InlineData("nach 12. März 1850", "AFT 12 MAR 1850")]
    [InlineData("geschätzt 1850", "EST 1850")]
    [InlineData("zwischen 1850 und 1860", "BET 1850 AND 1860")]
    [InlineData("1850-1860", "BET 1850 AND 1860")]
    [InlineData("ABT 1850", "ABT 1850")]
    public void Converts_typed_dates_to_the_stored_form(string typed, string stored)
    {
        Assert.True(GenealogyDate.TryNormalize(typed, out var value));
        Assert.Equal(stored, value);
    }

    [Theory]
    [InlineData("spring 1850")]
    [InlineData("03/12/1850")]
    [InlineData("31 Feb 1850")]
    public void Refuses_unclear_dates(string typed)
    {
        Assert.False(GenealogyDate.TryNormalize(typed, out var value));
        Assert.Equal(typed, value);
    }

    [Fact]
    public void Blank_is_no_date()
    {
        Assert.True(GenealogyDate.TryNormalize("  ", out var value));
        Assert.Null(value);
    }

    [Theory]
    [InlineData("en", "12 MAR 1850", "12 March 1850")]
    [InlineData("de", "12 MAR 1850", "12. März 1850")]
    [InlineData("en", "ABT 1850", "about 1850")]
    [InlineData("de", "ABT 1850", "um 1850")]
    [InlineData("de", "BET MAR 1850 AND 1860", "zwischen März 1850 und 1860")]
    [InlineData("de", "spring 1850", "spring 1850")]
    public void Shows_stored_dates_in_the_UI_language_and_reads_them_back(string culture, string stored, string shown)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            Assert.Equal(shown, GenealogyDate.Format(stored));
            if (GenealogyDate.TryNormalize(shown, out var again))
            {
                Assert.Equal(stored, again);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
