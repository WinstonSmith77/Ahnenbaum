using Ahnenbaum.Web.Services;

namespace Ahnenbaum.Tests;

public class LastViewTests
{
    [Theory]
    [InlineData("family/7")]
    [InlineData("family")]
    [InlineData("map")]
    [InlineData("person/3")]
    [InlineData("")]
    public void Forms_return_to_the_view_before_them(string view)
    {
        var last = new LastView();
        last.Visit("person/1");
        last.Visit(view);
        last.Visit("person/new?spouseOf=3");
        last.Visit("marriage/2/edit?personId=3");
        Assert.Equal(view, last.Or("person/9"));
    }

    [Fact]
    public void The_map_returns_to_the_tree_looked_at_last()
    {
        var last = new LastView();
        Assert.Equal("family", last.TreeAmong([3, 4]));
        last.Visit("family/3");
        last.Visit("map");
        last.Visit("person/4");
        Assert.Equal("family/3", last.TreeAmong([3, 4]));
        // Deleted, or added and undone.
        Assert.Equal("family", last.TreeAmong([4]));
        last.Visit("family");
        Assert.Equal("family", last.TreeAmong([3, 4]));
    }

    [Theory]
    [InlineData("3", "family/3")]
    [InlineData("5", "family")]
    [InlineData("", "family")]
    [InlineData("x", "family")]
    [InlineData(null, "family")]
    public void The_cookie_brings_back_the_person_selected_in_the_tree(string? cookie, string expected)
    {
        var last = new LastView();
        last.Load(cookie);
        last.Visit("map");
        Assert.Equal(expected, last.TreeAmong([3, 4]));
    }

    [Fact]
    public void The_cookie_follows_the_tree()
    {
        var (last, cookies) = (new LastView(), new List<string>());
        last.Changed += () => cookies.Add(last.Cookie);

        foreach (var page in new[] { "family/3", "map", "family", "family/4" })
        {
            last.Visit(page);
        }

        last.Forget();
        Assert.Equal(["3", "", "4", ""], cookies);
    }

    [Fact]
    public void An_import_gives_everyone_another_number_so_no_view_is_kept()
    {
        var last = new LastView();
        last.Visit("family/3");
        last.Forget();
        Assert.Equal("family", last.TreeAmong([3, 4]));
        Assert.Equal("", last.Or(""));
    }

    [Fact]
    public void Without_a_view_the_fallback_is_used()
    {
        var last = new LastView();
        last.Visit("person/3/edit");
        Assert.Equal("person/3", last.Or("person/3"));
        Assert.Equal("", last.AfterDeleting(3));
    }

    [Theory]
    [InlineData("person/3", "")]
    [InlineData("family/3", "family")]
    [InlineData("family/33", "family/33")]
    [InlineData("family", "family")]
    [InlineData("person/4", "person/4")]
    public void After_deleting_a_person_their_own_pages_are_avoided(string view, string expected)
    {
        var last = new LastView();
        last.Visit(view);
        Assert.Equal(expected, last.AfterDeleting(3));
    }
}
