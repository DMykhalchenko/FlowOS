using System.Security.Claims;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Pages.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2017 — bookings are cross-tenant: a student can have upcoming bookings across multiple
// studios in one flat, time-sorted list, with no single tenant claim required to see them.
public sealed class MyBookingsPageTests : FlowOSTestContext
{
    [Fact]
    public void BookingsAcrossMultipleStudios_RenderInOneFlatList_EachWithItsStudioName()
    {
        var now = DateTimeOffset.UtcNow;
        Services.AddSingleton<IStudentBookingClient>(new FakeBookingClient
        {
            Upcoming =
            [
                new EnrichedBookingDto(Guid.NewGuid(), Guid.NewGuid(), "Studio A", Guid.NewGuid(), "Vinyasa",
                    now.AddDays(2), now.AddDays(2).AddHours(1), "Confirmed", now, null, null),
                new EnrichedBookingDto(Guid.NewGuid(), Guid.NewGuid(), "Studio B", Guid.NewGuid(), "Pilates",
                    now.AddDays(1), now.AddDays(1).AddHours(1), "Confirmed", now, null, null),
            ],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".me-card").Count));
        Assert.Contains("Studio A", cut.Markup);
        Assert.Contains("Studio B", cut.Markup);
        Assert.Empty(cut.FindAll(".me-empty-state"));
    }

    [Fact]
    public void NoUpcomingBookings_ShowsFilledAssistEmptyState_WithBrowseStudiosAction()
    {
        Services.AddSingleton<IStudentBookingClient>(new FakeBookingClient { Upcoming = [] });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".me-empty-state")));
        var link = cut.Find(".me-empty-action");
        Assert.Equal("/discover", link.GetAttribute("href"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MyBookingsPage>());
    }

    private sealed class FakeBookingClient : IStudentBookingClient
    {
        public IReadOnlyList<EnrichedBookingDto> Upcoming { get; set; } = [];
        public IReadOnlyList<EnrichedBookingDto> History { get; set; } = [];

        public Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
            FlowOS.Modules.Booking.Domain.ValueObjects.ClientId clientId, CancellationToken cancellationToken)
            => Task.FromResult(Upcoming);

        public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
            FlowOS.Modules.Booking.Domain.ValueObjects.ClientId clientId, CancellationToken cancellationToken)
            => Task.FromResult(History);
    }
}
