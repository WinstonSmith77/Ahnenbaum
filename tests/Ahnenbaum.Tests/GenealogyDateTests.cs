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
    [InlineData("12. marts 1850", "12 MAR 1850")]
    [InlineData("maj 1850", "MAY 1850")]
    [InlineData("cirka 1850", "ABT 1850")]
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
    [InlineData("between 1860 and 1850")]
    [InlineData("1860-1850")]
    [InlineData("after 9999")]
    [InlineData("before 001")]
    [InlineData("0000")]
    [InlineData("0 Mar 1850")]
    public void Refuses_unclear_dates(string typed)
    {
        Assert.False(GenealogyDate.TryNormalize(typed, out var value));
        Assert.Equal(typed, value);
    }

    [Fact]
    public void Reads_every_month_in_every_UI_language()
    {
        // The forms show stored dates in the language of the reader; saving must not refuse them.
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in Ahnenbaum.Web.Localization.Cultures)
            {
                CultureInfo.CurrentUICulture = new CultureInfo(culture);
                foreach (var month in new[] { "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" })
                {
                    foreach (var stored in new[] { $"12 {month} 1850", $"ABT {month} 1850", $"EST {month} 1850", $"BEF {month} 1850", $"AFT {month} 1850", $"BET {month} 1850 AND 1860" })
                    {
                        var shown = GenealogyDate.Format(stored);
                        Assert.True(GenealogyDate.TryNormalize(shown, out var again), $"{culture}: {shown}");
                        Assert.Equal(stored, again);
                    }
                }
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Theory]
    [InlineData("AFT 9999")]
    [InlineData("BEF 001")]
    [InlineData("0000")]
    [InlineData("MAR 0000")]
    [InlineData("ABT 0000")]
    [InlineData("31 FEB 1850")]
    [InlineData("0 MAR 1850")]
    public void Dates_outside_the_calendar_have_no_range(string stored) =>
        Assert.Equal((null, null), GenealogyDate.Range(stored));

    [Theory]
    [InlineData("12 1850")]
    [InlineData("ABT 12 1850")]
    public void A_day_without_a_month_is_unclear_and_shown_as_it_is(string stored)
    {
        Assert.False(GenealogyDate.IsValid(stored));
        Assert.Equal(stored, GenealogyDate.Format(stored));
        Assert.Equal((null, null), GenealogyDate.Range(stored));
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
    [InlineData("da", "12 MAR 1850", "12. marts 1850")]
    [InlineData("da", "ABT MAY 1850", "omkring maj 1850")]
    [InlineData("da", "EST 1850", "anslået 1850")]
    [InlineData("da", "BEF 1850", "før 1850")]
    [InlineData("da", "AFT 1 OCT 1850", "efter 1. oktober 1850")]
    [InlineData("da", "BET MAR 1850 AND 1860", "mellem marts 1850 og 1860")]
    [InlineData("de", "spring 1850", "spring 1850")]
    public void Shows_stored_dates_in_the_UI_language_and_reads_them_back(string culture, string stored, string shown)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            Assert.Equal(shown, GenealogyDate.Format(stored));
            // An unclear date is shown as it is and stays unclear.
            Assert.Equal(GenealogyDate.IsValid(stored), GenealogyDate.TryNormalize(shown, out var again));
            Assert.Equal(stored, again);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
