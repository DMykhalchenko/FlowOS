using System.Globalization;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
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
        bool isBookingOpen = true, DateTimeOffset? bookingOpensAtUtc = null,
        StudioPublicTeacher[]? teachers = null, params AvailableSlotDto[] slots)
    {
        Services.AddSingleton<IStudioPublicHomeClient>(
            new FakeStudioPublicHomeClient(slots, teachers ?? [], isBookingOpen, bookingOpensAtUtc));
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

        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: opensAt, slots: [Slot(slotId)]);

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
        var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: DateTimeOffset.UtcNow.AddDays(5), slots: [Slot(Guid.NewGuid())]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".sh-booking-opens-at")));
    }

    // #3763 — the gate line must say the space itself is not open yet, not only that booking isn't.
    // Both halves read the same Tenant.BookingOpensAtUtc value; a visitor must never see the two
    // dates disagree.
    [Fact]
    public void Gated_OpensAtLineNamesBothTheSpaceAndBooking()
    {
        InCulture("uk", () =>
        {
            var cut = RenderPage(isBookingOpen: false, bookingOpensAtUtc: new DateTimeOffset(2026, 8, 28, 0, 0, 0, TimeSpan.Zero), slots: [Slot(Guid.NewGuid())]);

            cut.WaitForAssertion(() =>
            {
                var text = cut.Find(".sh-booking-opens-at").TextContent;
                Assert.Contains("Простір відкривається", text);
                Assert.Contains("запис на заняття", text);
                Assert.Contains("28 серпня", text);
            });
        });
    }

    private static void InCulture(string culture, Action body)
    {
        var originalUi = CultureInfo.CurrentUICulture;
        var original = CultureInfo.CurrentCulture;
        try
        {
            var ci = new CultureInfo(culture);
            CultureInfo.CurrentUICulture = ci;
            CultureInfo.CurrentCulture = ci;
            body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalUi;
            CultureInfo.CurrentCulture = original;
        }
    }

    // Control: a tenant nobody gated (the default) must keep booking exactly as before — the CTA reads
    // as an ask, rows link to the booking route, and no opens-at line appears.
    [Fact]
    public void Ungated_CtaAsksToBook_RowsLinkToBooking_NoOpensAtLine()
    {
        var slotId = Guid.NewGuid();

        var cut = RenderPage(isBookingOpen: true, bookingOpensAtUtc: null, slots: [Slot(slotId)]);

        cut.WaitForAssertion(() =>
        {
            var cta = cut.Find("a.sh-cta");
            Assert.Equal("Book a class", cta.TextContent);
            Assert.Single(cut.FindAll($"a[href='/s/{Slug}/book/{slotId}']"));
            Assert.Empty(cut.FindAll(".sh-booking-opens-at"));
        });
    }

    // #3728 — a teacher with a Slug is offered as a link to `/p/{slug}`; one without stays plain text.
    // Both rows in the same render so "no link" cannot be explained by a fixture with no teacher at all.
    [Fact]
    public void Teachers_WithASlug_LinkToTheirPublicProfile_WithoutOneStayPlainText()
    {
        var linked = new StudioPublicTeacher(Guid.NewGuid(), "Маргарита Михальченко", Guid.NewGuid(), null, "marharyta-mykhalchenko");
        var unlinked = new StudioPublicTeacher(Guid.NewGuid(), "Олена", null, null, null);

        var cut = RenderPage(teachers: [linked, unlinked]);

        cut.WaitForAssertion(() =>
        {
            var link = cut.Find("a[href='/p/marharyta-mykhalchenko']");
            Assert.Equal("Маргарита Михальченко", link.TextContent);

            Assert.Contains("Олена", cut.Markup);
            Assert.DoesNotContain(cut.FindAll("a.sh-teacher-name"), a => a.TextContent == "Олена");
        });
    }

    private sealed class FakeStudioPublicHomeClient(
        AvailableSlotDto[] slots, StudioPublicTeacher[] teachers, bool isBookingOpen, DateTimeOffset? bookingOpensAtUtc) : IStudioPublicHomeClient
    {
        public Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult<StudioPublicHome?>(new StudioPublicHome(
                "Demo Studio", tenantSlug, "вул. Прикладна, 1", "Київ", null, null,
                slots, teachers, isBookingOpen, bookingOpensAtUtc));
    }

    private sealed class FakePublicContentClient : IPublicContentClient
    {
        public Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
            string tenantSlug, string slug, CancellationToken cancellationToken) => Task.FromResult<PublicContentPageDto?>(null);

        public Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(
            string tenantSlug, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PublicContentPageLink>>([]);
    }
}
