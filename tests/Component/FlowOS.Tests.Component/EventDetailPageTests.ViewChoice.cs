using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Xunit;
using Xunit.Abstractions;

namespace FlowOS.Tests.Component;

public sealed partial class EventDetailPageTests
{
    // #10828 (D52-E14, layer 4) — which view the class sheet draws, per viewer × class state, with no step open. The old body (`.ev-hero`) is gone: every row names a view with a ratified board, and a state
    // that draws none («none») fails here. Not reached by this guard: steps (see audit-eventdetail-steps-2026-11-18.md).
    private string WhichBody(IRenderedComponent<Microsoft.AspNetCore.Components.CascadingValue<Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>>> cut)
    {
        cut.WaitForState(() => cut.Markup.Contains("esv") || cut.Markup.Contains("eov") || cut.Markup.Contains("efv") || cut.Markup.Contains("eqv") || cut.Markup.Contains("ev-bhead") || cut.Markup.Contains("ev-hero") || cut.Markup.Contains("ev-msg"), TimeSpan.FromSeconds(3));
        var found = new List<string>();
        foreach (var (css, name) in new[] { ("[data-testid=esv-state]:not(.esv-eyebrow--booked)", "closed"), (".esv-eyebrow--booked", "booked"), (".esv", "student"), (".eov", "owner"), (".efv", "follower"), (".eqv", "queue"), (".ev-bhead", "booked"), (".ev-msg", "notfound"), (".ev-hero", "LEGACY") })
            if (cut.FindAll(css).Count > 0) found.Add(name);
        if (found.Contains("closed") || found.Contains("booked")) found.Remove("student");
        found = found.Distinct().ToList();
        return found.Count == 0 ? "none" : string.Join("+", found);
    }

    public static TheoryData<string, string> ViewChoiceRows() => new()
    {
        { "student|open|ahead", "student" },
        { "student|individual", "student" },
        { "student|started", "closed" },
        { "student|cancelled", "closed" },
        { "student|draft", "notfound" },
        { "student|studioless", "student" },
        { "booked|ahead", "booked" },
        { "booked|individual", "booked" },
        { "booked|studioless", "booked" },
        { "booked|started", "closed" },
        { "queued|ahead", "queue" },
        { "queued|started", "closed" },
        { "guest|ahead", "student" },
        { "guest|started", "closed" },
        { "guest|studioless", "student" },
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
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    public void TheStudentSheet_DrawsTheIndividualClassAndTheClassWithNoStudioAsTheirBoardsDo(bool individual, bool taken, bool studioless)
    {
        var t = Guid.NewGuid();
        var model = new EventDetailViewModel(Guid.NewGuid(), "Розмовна англійська", Upcoming, Upcoming.AddHours(1), studioless ? "" : "My Studio", studioless ? null : t, "Марія", Guid.NewGuid(), individual ? 1 : 8, taken ? (individual ? 1 : 8) : 0, "BookingOpen", null, 35000, EventType: individual ? "Individual" : "Class");
        UseClient(model);

        var cut = RenderAs(model.SlotId, StudentUser(Guid.NewGuid()));

        Assert.Equal("student", WhichBody(cut));
        Assert.Equal(individual && taken, cut.FindAll("[data-testid=esv-seat-taken]").Count == 1);
        Assert.Equal(!(individual && taken), cut.FindAll("[data-testid=esv-price]").Count == 1);   // the taken seat draws no price, the others do
        Assert.Equal(!individual, cut.FindAll("[data-testid=esv-seats]").Count == 1);   // a class of one seat has no «Місця»; the studio-less one has them (board EventStudentSolo)
        if (individual) Assert.Contains("one seat", cut.Find("[data-testid=esv-chip]").TextContent);
        if (studioless) Assert.Empty(cut.FindAll("[data-testid=esv-teacher]"));   // the teacher is over the title, the «Веде» row is not repeated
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

    [Theory]
    [InlineData(1, "yes", true)]
    [InlineData(2, "none", false)]
    [InlineData(0, "none", false)]
    public void TheBookedStudentOfAClassThatIsOver_ReadsTheirOwnMarkUnderTheDate(int mark, string value, bool green)
    {
        var t = Guid.NewGuid();
        var model = new EventDetailViewModel(Guid.NewGuid(), "Вечірня Yin", StartedClass, StartedClass.AddHours(1), "My Studio", t, "Марія", Guid.NewGuid(), 8, 4, "BookingOpen", null, 30000, EventType: "Class");
        _myMark = (FlowOS.Modules.Attendance.Application.Queries.StudentMark)mark;
        UseClient(model, myBooking: Guid.NewGuid());

        var cut = RenderAs(model.SlotId, StudentUser(Guid.NewGuid()));
        cut.WaitForState(() => cut.FindAll("[data-testid=esv-mark]").Count == 1);

        Assert.Equal("closed", WhichBody(cut));
        var line = cut.Find("[data-testid=esv-mark]");
        Assert.Contains(value, line.TextContent);
        Assert.Equal(green, line.QuerySelector("b")!.ClassList.Contains("esv-mark-yes"));
    }
}
