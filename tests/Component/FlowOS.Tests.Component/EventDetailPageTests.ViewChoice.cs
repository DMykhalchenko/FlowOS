using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Xunit;
using Xunit.Abstractions;

namespace FlowOS.Tests.Component;

public sealed partial class EventDetailPageTests
{
    // #10828 (D52-E14) — which body the class sheet draws, per viewer × class state, with no step open. «LEGACY» is the old body (`.ev-hero`). The rows expecting it are the debt of the stack:
    // each is a state with no ratified board (audit-legacy-body-reach-2026-12-09.md names the owner question behind it). The list only shrinks: a row that stops being legacy must be edited
    // to its new view here, and a row that starts to be legacy fails. Not reached by this guard: steps (see audit-eventdetail-steps-2026-11-18.md).
    private string WhichBody(IRenderedComponent<Microsoft.AspNetCore.Components.CascadingValue<Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>>> cut)
    {
        cut.WaitForState(() => cut.Markup.Contains("esv") || cut.Markup.Contains("eov") || cut.Markup.Contains("efv") || cut.Markup.Contains("eqv") || cut.Markup.Contains("ev-bhead") || cut.Markup.Contains("ev-hero") || cut.Markup.Contains("ev-msg"), TimeSpan.FromSeconds(3));
        var found = new List<string>();
        foreach (var (css, name) in new[] { ("[data-testid=esv-state]", "closed"), (".esv", "student"), (".eov", "owner"), (".efv", "follower"), (".eqv", "queue"), (".ev-bhead", "booked"), (".ev-msg", "notfound"), (".ev-hero", "LEGACY") })
            if (cut.FindAll(css).Count > 0) found.Add(name);
        if (found.Contains("closed")) found.Remove("student");
        return found.Count == 0 ? "none" : string.Join("+", found);
    }

    public static TheoryData<string, string> ViewChoiceRows() => new()
    {
        { "student|open|ahead", "student" },
        { "student|individual", "LEGACY" },
        { "student|started", "closed" },
        { "student|cancelled", "closed" },
        { "student|draft", "notfound" },
        { "student|studioless", "LEGACY" },
        { "booked|ahead", "booked" },
        { "booked|individual", "booked" },
        { "booked|studioless", "booked" },
        { "booked|started", "LEGACY" },
        { "queued|ahead", "queue" },
        { "queued|started", "closed" },
        { "guest|ahead", "student" },
        { "guest|started", "closed" },
        { "guest|studioless", "LEGACY" },
        { "host|ahead", "owner" },
        { "host|started", "owner" },
        { "host|cancelled", "owner" },
        { "host|draft", "owner" },
        { "host|individual", "owner" },
    };

    [Theory]
    [MemberData(nameof(ViewChoiceRows))]
    public void TheClassSheet_DrawsTheBodyOfItsRole_AndOnlyTheListedStatesStillDrawTheOldOne(string row, string expected)
    {
        var parts = row.Split('|');
        var who = parts[0];
        var state = parts[1];
        var t = Guid.NewGuid();
        var studioLess = state == "studioless";
        var start = state == "started" ? StartedClass : Upcoming;
        var status = state switch { "cancelled" => "Cancelled", "draft" => "Draft", _ => "BookingOpen" };
        var type = state == "individual" ? "Individual" : "Class";
        var model = new EventDetailViewModel(Guid.NewGuid(), "Вечірня Yin", start, start.AddHours(1), studioLess ? "" : "My Studio", studioLess ? null : t, "Марія", Guid.NewGuid(), 8, 4, status, null, 30000, EventType: type);
        var tenantId = model.TenantId ?? Guid.Empty;
        UseClient(model, myBooking: who == "booked" ? Guid.NewGuid() : null,
            myQueueEntry: who == "queued" ? new FlowOS.Web.Booking.StudentQueuedEntryDto(Guid.NewGuid(), tenantId, "My Studio", model.SlotId, model.Title, model.StartUtc, model.EndUtc, 2) : null);
        System.Security.Claims.ClaimsPrincipal user = who switch
        {
            "host" => HostUser(Guid.NewGuid(), tenantId),
            "guest" => new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity()),
            _ => StudentUser(Guid.NewGuid()),
        };
        if (who == "host") ActivateHostFacet();
        if (who == "queued") JSInterop.Setup<string>("flowosPushPermission").SetResult("default");

        var cut = RenderAs(model.SlotId, user);

        Assert.Equal(expected, WhichBody(cut));
    }

    [Theory]
    [InlineData("queued|started", true)]
    [InlineData("queued|cancelled", false)]
    [InlineData("student|started", false)]
    public void TheClosedSheet_SaysTheQueueWasMissed_OnlyForWhoWaitedAndOnlyWhenTheClassIsNotCancelled(string row, bool expectsLine)
    {
        var parts = row.Split('|');
        var t = Guid.NewGuid();
        var start = parts[1] == "started" ? StartedClass : Upcoming;
        var status = parts[1] == "cancelled" ? "Cancelled" : "BookingOpen";
        var model = new EventDetailViewModel(Guid.NewGuid(), "Вечірня Yin", start, start.AddHours(1), "My Studio", t, "Марія", Guid.NewGuid(), 8, 4, status, null, 30000);
        UseClient(model, myQueueEntry: parts[0] == "queued" ? new FlowOS.Web.Booking.StudentQueuedEntryDto(Guid.NewGuid(), t, "My Studio", model.SlotId, model.Title, model.StartUtc, model.EndUtc, 2) : null);
        if (parts[0] == "queued") JSInterop.Setup<string>("flowosPushPermission").SetResult("default");

        var cut = RenderAs(model.SlotId, StudentUser(Guid.NewGuid()));

        Assert.Equal("closed", WhichBody(cut));
        Assert.Equal(expectsLine, cut.FindAll("[data-testid=esv-queue]").Count == 1);
        if (expectsLine) Assert.Contains("no seat came free", cut.Find("[data-testid=esv-queue]").TextContent);
    }
}
