using System.Security.Claims;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Pages.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2017 — history is cross-tenant: a student's past bookings can span studios in one flat list.
public sealed class MyHistoryPageTests : FlowOSTestContext
{
    [Fact]
    public void HistoryAcrossMultipleStudios_RenderInOneFlatList_EachWithItsStudioName()
    {
        var now = DateTimeOffset.UtcNow;
        Services.AddSingleton<IStudentBookingClient>(new FakeBookingClient
        {
            History =
            [
                new EnrichedBookingDto(Guid.NewGuid(), Guid.NewGuid(), "Studio A", Guid.NewGuid(), "Vinyasa",
                    now.AddDays(-2), now.AddDays(-2).AddHours(1), "Cancelled", now, now, "client_cancelled"),
                new EnrichedBookingDto(Guid.NewGuid(), Guid.NewGuid(), "Studio B", Guid.NewGuid(), "Pilates",
                    now.AddDays(-1), now.AddDays(-1).AddHours(1), "Confirmed", now, null, null),
            ],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".me-card").Count));
        Assert.Contains("Studio A", cut.Markup);
        Assert.Contains("Studio B", cut.Markup);
    }

    [Fact]
    public void NoHistory_ShowsFilledAssistEmptyState_WithBrowseStudiosAction()
    {
        Services.AddSingleton<IStudentBookingClient>(new FakeBookingClient { History = [] });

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
            .AddChildContent<MyHistoryPage>());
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
