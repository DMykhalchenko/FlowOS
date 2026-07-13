using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2417 — StudentDetail replaces the fd-ns-* card's inline «Привітати» button: the action lives on
// the contextual nav-dock (ShellDockState), mirroring EventDetail's Dock.Enter/Exit pattern.
public sealed class StudentDetailTests : FlowOSTestContext
{
    [Fact]
    public void RendersName_AndDiscipline()
    {
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent(discipline: "Yoga")));

        Assert.Equal("Марія К.", cut.Find(".sd-hero-title").TextContent.Trim());
        Assert.Equal("Yoga", cut.Find(".sd-hero-ctx").TextContent.Trim());
    }

    [Fact]
    public void NotWelcomed_DockOffersGreet_AsAPrimaryKey()
    {
        // IconName ("check"/"back-arrow") is asserted rather than Label — the label text is localized
        // (resolves per-culture; "Привітати" only holds under uk-UA), the icon name is not.
        Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, false));

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.NotNull(dock.Current);
        var keys = dock.Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary);
        Assert.Contains(keys, k => k.IconName == "back-arrow");
    }

    [Fact]
    public void AlreadyWelcomed_DockIsCloseOnly()
    {
        Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        var keys = dock.Current!.Keys!;
        Assert.DoesNotContain(keys, k => k.IconName == "check");
        Assert.Contains(keys, k => k.IconName == "back-arrow");
    }

    [Fact]
    public async Task GreetKey_InvokesOnGreet_ThenOnClose()
    {
        var greeted = false;
        var closed = false;
        Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, false)
            .Add(c => c.OnGreet, () => greeted = true)
            .Add(c => c.OnClose, () => closed = true));

        var dock = Services.GetRequiredService<ShellDockState>();
        var greetKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await greetKey.OnClick();

        Assert.True(greeted);
        Assert.True(closed);
    }

    [Fact]
    public void Dispose_ExitsTheDock()
    {
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.True(dock.ContextActive);

        cut.Instance.Dispose();

        Assert.False(dock.ContextActive);
    }

    private static NewStudentFeedItem MakeStudent(string? discipline = null) =>
        new(Guid.NewGuid(), "Марія К.", discipline, "wood", null, DateTimeOffset.UtcNow);
}
