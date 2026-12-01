using Tec.Core.Services;

namespace Tec.Core.Tests;

public sealed class FocusHistoryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset Ms(int ms) => T0.AddMilliseconds(ms);

    [Fact]
    public void Empty_history_knows_no_element()
    {
        Assert.Null(new FocusHistory<string>().GetAt(Ms(0)));
    }

    [Fact]
    public void Returns_the_element_focused_at_that_moment()
    {
        var history = new FocusHistory<string>();
        history.Add(Ms(0), "usuario");
        history.Add(Ms(100), "contraseña");

        Assert.Equal("usuario", history.GetAt(Ms(50)));
        Assert.Equal("contraseña", history.GetAt(Ms(100)));
        Assert.Equal("contraseña", history.GetAt(Ms(5000)));
    }

    [Fact]
    public void A_moment_before_any_focus_change_knows_no_element()
    {
        var history = new FocusHistory<string>();
        history.Add(Ms(100), "usuario");

        Assert.Null(history.GetAt(Ms(50)));
    }

    [Fact]
    public void A_change_recorded_late_is_placed_by_its_time()
    {
        var history = new FocusHistory<string>();
        history.Add(Ms(0), "usuario");
        history.Add(Ms(200), "aceptar");
        history.Add(Ms(100), "contraseña");

        Assert.Equal("contraseña", history.GetAt(Ms(150)));
        Assert.Equal("aceptar", history.GetAt(Ms(250)));
    }

    [Fact]
    public void Keeps_only_the_most_recent_changes()
    {
        var history = new FocusHistory<string>(capacity: 2);
        history.Add(Ms(0), "a");
        history.Add(Ms(100), "b");
        history.Add(Ms(200), "c");

        Assert.Equal(2, history.Count);
        Assert.Null(history.GetAt(Ms(50)));
        Assert.Equal("b", history.GetAt(Ms(150)));
    }
}
