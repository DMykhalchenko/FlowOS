// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using Microsoft.AspNetCore.Components;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13667, D52-X107 — the owner of a shared membership with a child books and cancels for the household from the class sheet.
public sealed partial class EventDetailPageTests
{
    private static readonly Guid FamilyChildId = Guid.NewGuid();

    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, IFamilyBookingClient Households, FakeEventDetailClient Client) RenderFamily(
        Guid? childBooking = null, Guid? ownBooking = null, int visits = 5, int? hybridHallBooked = null, int otherMembers = 0)
    {
        var id = Guid.NewGuid();
        var model = new EventDetailViewModel(id, "Вечірня віньяса", Upcoming, Upcoming.AddHours(1), "My Studio", Guid.NewGuid(), "Олена", null, 8, 4, "BookingOpen", null, 25000);
        var client = new FakeEventDetailClient(
            hybridHallBooked is { } hall ? model with { Format = "Hybrid", Booked = 8, HallBooked = hall } : model,
            myBooking: ownBooking, hasMembership: true);
        var households = Substitute.For<IFamilyBookingClient>();
        households.GetAsync(id, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(new FamilyBooking("Family 8", visits, 8, Unlimited: false, OwnDrawsHere: true, [new FamilyChild(FamilyChildId, "Марко", childBooking)],
                Here: (childBooking is null ? 0 : 1) + (ownBooking is null ? 0 : 1) + otherMembers));
        households.BookAsync(id, Arg.Any<PlatformActorId>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(1);

        Services.AddScoped<IEventDetailClient>(_ => client);
        Services.AddScoped(_ => households);
        Services.AddScoped<FlowOS.Web.Student.IFollowClient>(_ => new NullFollowClient());
        Services.AddScoped<FlowOS.Web.Attendance.IAttendanceAdminClient>(_ => _attendanceClient);
        Services.AddScoped(_ => Substitute.For<FlowOS.Web.Attendance.IConductorPhoneAddClient>());
        Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient>(_ => new NullWalkInPaymentClient());

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(StudentUser(Guid.NewGuid()))))
            .AddChildContent<EventDetail>(cps => cps.Add(p => p.SlotId, id).Add(p => p.AsPage, true)));
        cut.WaitForElement(".esv");
        return (cut, households, client);
    }

    private Task PressDock(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string label)
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.AllKeys(), k => k.Label == label));
        return cut.InvokeAsync(() => dock.AllKeys().First(k => k.Label == label).OnClick.InvokeAsync());
    }

    [Fact]
    public async Task FamilyOwner_PressingBook_IsAskedWho_AndBothAreBooked()
    {
        var (cut, households, client) = RenderFamily();

        await PressDock(cut, "Book");
        Assert.False(client.Registered);
        cut.WaitForElement("[data-testid='family-sheet']");
        Assert.Contains("2 visits will be drawn", cut.Find("[data-testid='family-note']").TextContent);

        await cut.Find("[data-testid='family-book'] button").ClickAsync();

        cut.WaitForAssertion(() => Assert.True(client.Registered));
        await households.Received(1).BookAsync(Arg.Any<Guid>(), Arg.Any<PlatformActorId>(),
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == FamilyChildId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FamilyOwner_WithOneVisitForTwo_CannotBookBoth_UntilOnePickIsDropped()
    {
        var (cut, _, _) = RenderFamily(visits: 1);

        await PressDock(cut, "Book");

        cut.WaitForElement("[data-testid='family-short']");
        Assert.True(cut.Find("[data-testid='family-book'] button").HasAttribute("disabled"));

        cut.Find("[data-testid='family-pick-self'] input").Change(false);

        Assert.Empty(cut.FindAll("[data-testid='family-short']"));
        Assert.False(cut.Find("[data-testid='family-book'] button").HasAttribute("disabled"));
    }

    [Fact]
    public void OnlyTheChildBooked_ShowsThemAndOffersTheOwnerTheirOwnRow()
    {
        var (cut, _, _) = RenderFamily(childBooking: Guid.NewGuid());

        Assert.Contains("Марко", cut.Find("[data-testid='esv-state']").TextContent);
        Assert.Single(cut.FindAll("[data-testid='family-cancel']"));
        Assert.Single(cut.FindAll("[data-testid='family-add']"));
        Assert.DoesNotContain(Services.GetRequiredService<ShellDockState>().AllKeys(), k => k.Label == "Book");
    }

    // #14110 — the child already on the class has their visit spoken for: 5 held, one for them, one for the owner now.
    [Fact]
    public async Task WithTheChildAlreadyOnTheClass_WhoToBook_PromisesWhatIsLeftAfterBoth()
    {
        var (cut, _, _) = RenderFamily(childBooking: Guid.NewGuid());

        await cut.Find("[data-testid='family-add'] button").ClickAsync();

        cut.WaitForElement("[data-testid='family-sheet']");
        Assert.Contains("3 of 8", cut.Find("[data-testid='family-note']").TextContent);
    }

    // #14109 — a child is booked into a hall seat: a hybrid class offers them one while the hall has it, whoever is booked online, and not when it has none.
    // #14110 — another adult member of the membership books for themself; the sheet knows them only by the count of the class.
    [Fact]
    public async Task WithAnotherMemberOnTheClass_WhoToBook_CountsTheirVisitToo()
    {
        var (cut, _, _) = RenderFamily(otherMembers: 1);

        await PressDock(cut, "Book");

        Assert.Contains("2 of 8", cut.Find("[data-testid='family-note']").TextContent);
    }

    [Fact]
    public void TheBookedList_LeavesOutEveryVisitOfTheClass()
    {
        var (cut, _, _) = RenderFamily(childBooking: Guid.NewGuid(), otherMembers: 1);

        var note = cut.Find("[data-testid='family-drawn']").TextContent;
        Assert.Contains("3 of 8", note);
    }

    [Theory]
    [InlineData(4, 1)]
    [InlineData(8, 0)]
    public void AHybridClass_OffersTheChildASeat_OnlyWhileTheHallHasOne(int hallBooked, int offered)
    {
        var (cut, _, _) = RenderFamily(ownBooking: Guid.NewGuid(), hybridHallBooked: hallBooked);

        Assert.Equal(offered, cut.FindAll("[data-testid='family-add']").Count);
    }

    [Fact]
    public async Task CancellingTheChild_AsksFirst_AndCancelsTheChildsBooking()
    {
        var childBooking = Guid.NewGuid();
        var (cut, _, client) = RenderFamily(childBooking: childBooking, ownBooking: Guid.NewGuid());

        await cut.Find("[data-testid='family-cancel'] button").ClickAsync();
        Assert.Empty(client.CancelCalls);

        await PressDock(cut, "Cancel booking");

        cut.WaitForAssertion(() => Assert.Equal(childBooking, Assert.Single(client.CancelCalls).Item1));
    }
}
