using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #3745 — the launch-window booking-acceptance gate on the studio front door (/s/{Slug}): the schedule
// stays visible, but while `Tenant.BookingOpensAtUtc` is in the future no row links into a booking flow
// the server would refuse, the CTA reads as a look rather than an ask, and an honest opens-at line
// appears. Every negative here carries its control in the same file, the discipline
// StudioPublicHomeClientTests already documents: an "absent" assertion must fail for a client that
// simply rendered nothing.
public sealed class StudioPublicHomePageTests : FlowOSTestContext
{
    private const string Slug = "demo-studio";

    private IRenderedComponent<StudioPublicHomePage> RenderPage(
        bool isBookingOpen = true, DateTimeOffset? bookingOpensAtUtc = null, params AvailableSlotDto[] slots)
    {
        Services.AddSingleton<IStudioPublicHomeClient>(
            new FakeStudioPublicHomeClient(slots, isBookingOpen, bookingOpensAtUtc));
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient());
        return Render<StudioPublicHomePage>(p => p.Add(c => c.Slug, Slug));
    }

    private static AvailableSlotDto Slot(Guid id) =>
        new(id, "Ранкова практика", DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow.AddHours(3), 10, 4);

    [Fact]
    public void Gated_ScheduleStillRenders_ButNoRowLinksToBooking()
    {
        var slotId = Guid.NewGuid();
        var opensAt = DateTimeOffset.UtcNow.AddDays(5);

        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: opensAt, Slot(slotId));

        cut.WaitForAssertion(() =>
        {
            // The schedule stays informational — the row's own text still renders.
            Assert.Contains("Ранкова практика", cut.Markup);
            // ...but it is not a link into /s/{slug}/book/{id}.
            Assert.Empty(cut.FindAll($"a[href='/s/{Slug}/book/{slotId}']"));
        });
    }

    [Fact]
    public void Gated_CtaReadsAsAPreview_SameTarget()
    {
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5));

        cut.WaitForAssertion(() =>
        {
            var cta = cut.Find("a.sh-cta");
            Assert.Equal($"/s/{Slug}/classes", cta.GetAttribute("href"));
            Assert.Equal("View schedule", cta.TextContent);
        });
    }

    [Fact]
    public void Gated_ShowsTheHonestOpensAtLine()
    {
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5), Slot(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-booking-opens-at")));
    }

    // Control: a tenant nobody gated (the default) must keep booking exactly as before — the CTA reads
    // as an ask, rows link to the booking route, and no opens-at line appears.
    [Fact]
    public void Ungated_CtaAsksToBook_RowsLinkToBooking_NoOpensAtLine()
    {
        var slotId = Guid.NewGuid();

        var cut = RenderPage(isBookingOpen: true, bookingOpensAtUtc: null, Slot(slotId));

        cut.WaitForAssertion(() =>
        {
            var cta = cut.Find("a.sh-cta");
            Assert.Equal("Book a class", cta.TextContent);
            Assert.Single(cut.FindAll($"a[href='/s/{Slug}/book/{slotId}']"));
            Assert.Empty(cut.FindAll(".sh-booking-opens-at"));
        });
    }

    // #3719 — the not-found body already rendered correctly (sh-not-found); the HTTP status answered
    // 200 regardless, indistinguishable from a real studio to anything reading the status line rather
    // than the markup. This is the assertion that would have failed before the fix.
    [Fact]
    public void UnknownSlug_AnswersHttp404()
    {
        Services.AddSingleton<IStudioPublicHomeClient>(new NullStudioPublicHomeClient());
        Services.AddSingleton<IPublicContentClient>(new FakePublicContentClient());
        var httpContext = new DefaultHttpContext();

        var cut = Render<CascadingValue<HttpContext>>(parameters => parameters
            .Add(p => p.Value, httpContext)
            .AddChildContent<StudioPublicHomePage>(page => page.Add(c => c.Slug, "nope")));

        cut.WaitForAssertion(() => Assert.Equal(StatusCodes.Status404NotFound, httpContext.Response.StatusCode));
    }

    private sealed class NullStudioPublicHomeClient : IStudioPublicHomeClient
    {
        public Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioPublicHome?>(null);
    }

    private sealed class FakeStudioPublicHomeClient(
        AvailableSlotDto[] slots, bool isBookingOpen, DateTimeOffset? bookingOpensAtUtc) : IStudioPublicHomeClient
    {
        public Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioPublicHome?>(new StudioPublicHome(
                "Demo Studio", tenantSlug, "вул. Прикладна, 1", "Київ", null, null,
                slots, [], isBookingOpen, bookingOpensAtUtc));
    }

    private sealed class FakePublicContentClient : IPublicContentClient
    {
        public Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
            string tenantSlug, string slug, CancellationToken cancellationToken) => Task.FromResult<PublicContentPageDto?>(null);

        public Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(
            string tenantSlug, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PublicContentPageLink>>([]);
    }
}
