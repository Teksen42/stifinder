using Stifinder.App.Navigation;

namespace Stifinder.App.Tests;

public sealed class NavigationHistoryTests
{
    private static Location Folder(string path, string? select = null) => Location.Folder(path, select);

    [Fact]
    public void Starts_at_home_with_nowhere_to_go()
    {
        var history = new NavigationHistory();

        Assert.Equal(Page.Home, history.Current.Page);
        Assert.False(history.CanGoBack);
        Assert.False(history.CanGoForward);
        Assert.Null(history.Back());
        Assert.Null(history.Forward());
    }

    [Fact]
    public void Back_and_forward_walk_the_same_way()
    {
        var history = new NavigationHistory();
        history.Go(Folder(@"C:\a"));
        history.Go(Folder(@"C:\a\b"));

        Assert.Equal(@"C:\a", history.Back()!.Path);
        Assert.Equal(Page.Home, history.Back()!.Page);
        Assert.False(history.CanGoBack);
        Assert.Equal(@"C:\a", history.Forward()!.Path);
        Assert.Equal(@"C:\a\b", history.Forward()!.Path);
        Assert.False(history.CanGoForward);
    }

    [Fact]
    public void Going_somewhere_new_forgets_the_way_forward()
    {
        var history = new NavigationHistory();
        history.Go(Folder(@"C:\a"));
        history.Back();
        history.Go(Folder(@"C:\b"));

        Assert.False(history.CanGoForward);
        Assert.Equal(Page.Home, history.Back()!.Page);
    }

    [Fact]
    public void The_same_place_twice_is_one_step()
    {
        var history = new NavigationHistory();
        history.Go(Folder(@"C:\Studie"));
        history.Go(Folder(@"c:\studie\", @"C:\Studie\P2"));

        Assert.Equal(@"C:\Studie\P2", history.Current.Select);
        Assert.Equal(Page.Home, history.Back()!.Page);
    }

    [Fact]
    public void Remembers_what_was_selected_when_coming_back()
    {
        var history = new NavigationHistory();
        history.Go(Folder(@"C:\a"));
        history.RememberSelection(@"C:\a\b");
        history.Go(Folder(@"C:\a\b"));

        Assert.Equal(@"C:\a\b", history.Back()!.Select);
    }

    [Fact]
    public void Typing_in_the_search_field_is_one_step_however_much_is_typed()
    {
        var history = new NavigationHistory();
        history.Go(Folder(@"C:\a"));
        history.Go(Location.Search("k"));
        history.Go(Location.Search("ko"));
        history.Go(Location.Search("kontrakt"));

        Assert.Equal("kontrakt", history.Current.Question);
        Assert.Equal(@"C:\a", history.Back()!.Path);
        Assert.Equal("kontrakt", history.Forward()!.Question);
    }

    [Fact]
    public void Old_steps_are_dropped_so_a_window_can_stay_open_for_weeks()
    {
        var history = new NavigationHistory();
        for (var i = 0; i < 500; i++)
        {
            history.Go(Folder($@"C:\{i}"));
        }

        var steps = 0;
        while (history.Back() is not null)
        {
            steps++;
        }

        Assert.InRange(steps, 50, 200);
    }
}
