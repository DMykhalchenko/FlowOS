// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Component;

// #5597 / canon §6c — the past-mark («Відбулося» et al.) belongs to a row whose SUBJECT is an event in
// time: something that takes place and then ends. Almost every feed projection carries a timestamp and
// almost none of them is such a subject, so the mark is opt-in (IEventFeedItem.SubjectIsEventInTime,
// default false) and this file is what keeps it that way.
//
// It exists because the opposite default was fixed FOUR times, one cell at a time — #3334 (client facet),
// #3373 («Клієнти»), #3760 (Content Hub), #5615 («Оплати») — and each fix named its own cell, so the next
// projection nobody had named inherited the defect. RentChargeFeedItem is the proof: it sits in the very
// «Оплати» cell #5615 had just corrected, was a fourth projection in it, and still rendered «Відбулося»
// afterwards. A rule written as a list of exceptions is re-broken by whatever is not on the list.
//
// WHICH IS WHY THE ASSERTION BELOW IS STRUCTURAL, NOT A WHITELIST OF NAMES. A first draft of this file
// compared the declaring types against a hardcoded list, and review caught that it only guarded the
// direction that can no longer fail: a new SLOT-shaped projection whose author forgot to opt in would
// render no mark, change no name on the list, and stay green — the same silent-by-construction failure
// this change exists to end, merely pointing the other way. The law is instead tied to FeedItemKind,
// which a projection must already choose: Kind.Schedule means "this row is a class", and a class is an
// event in time. Three Schedule-kind projections are NOT, each for a stated reason, and the exception
// list is short enough to read.
public sealed class FlowCardPastMarkSubjectLawTests : FlowOSTestContext
{
    // Kind.Schedule, but the subject is not a class occurrence. Each entry needs its reason here; a
    // fourth cannot be added without writing one.
    private static readonly IReadOnlyDictionary<string, string> ScheduleKindExceptions =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // The subject is a PRACTITIONER, not a class. Kind.Schedule only because the row sorts by the
            // person's next class; EndUtc is that future instant (or their profile-creation date when they
            // have none), neither of which is an occurrence this row reports on.
            ["PractitionerFeedItemDto"] = "the subject is a person, not a class",
        };

    [Fact]
    public void EveryScheduleKindProjection_EitherDeclaresTheMark_OrIsADeclaredException()
    {
        var offenders = Projections()
            .Where(p => p.Kind == FeedItemKind.Schedule)
            .Where(p => !p.Declares && !ScheduleKindExceptions.ContainsKey(p.Name))
            .Select(p => p.Name)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Kind.Schedule means the row is a class, and a class is an event in time. These declare "
            + $"neither SubjectIsEventInTime nor a reason in ScheduleKindExceptions: {string.Join(", ", offenders)}");
    }

    [Fact]
    public void NoProjectionOutsideScheduleKind_DeclaresTheMark()
    {
        var offenders = Projections()
            .Where(p => p.Kind != FeedItemKind.Schedule && p.Declares)
            .Select(p => $"{p.Name} ({p.Kind})")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"A payment, a client, an achievement, an order — these exist, they do not take place and end. "
            + $"Declaring the mark on one puts «Відбулося» on every row of its cell: {string.Join(", ", offenders)}");
    }

    // A declared exception that no longer exists is a comment pretending to be a rule — it would keep the
    // list looking considered while guarding nothing.
    [Fact]
    public void EveryDeclaredException_IsStillAScheduleKindProjectionThatDeclinesTheMark()
    {
        var live = Projections()
            .Where(p => p.Kind == FeedItemKind.Schedule && !p.Declares)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Equal(
            ScheduleKindExceptions.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList(),
            live.OrderBy(n => n, StringComparer.Ordinal).ToList());
    }

    // The control both assertions above need: if the probe could not tell a declared override from the
    // inherited default, "no offenders" would pass for a reason that has nothing to do with the rule —
    // an instrument that cannot say "no" is not evidence (AGENTS.md → Evidence).
    [Fact]
    public void TheProbeDistinguishesADeclaredOverrideFromTheInheritedDefault()
    {
        var byName = Projections().ToDictionary(p => p.Name, StringComparer.Ordinal);

        Assert.True(byName["SlotFeedItem"].Declares);
        Assert.False(byName["PaymentFeedItem"].Declares);
    }

    // The projection the opt-out default actually left broken, asserted on the real record rather than a
    // double: a rent charge in the landlord's «Оплати» cell, recorded three hours ago, carries no mark.
    [Fact]
    public void RentChargeRow_RecordedInThePast_CarriesNoPastMark()
    {
        var item = new RentChargeFeedItem(new RentChargeDto(
            Guid.NewGuid(), Guid.NewGuid(), "Простір Синтез", "Practitioner", Guid.NewGuid(),
            "Олена Коваль", "occurrence-1", 120_00, "Due",
            DateTimeOffset.UtcNow.AddHours(-3), null, null, null, null));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Empty(cut.FindAll(".fc-past-label"));
    }

    // #5700 — the case the old StartUtc boundary got wrong: a class that started ten minutes ago and has
    // not yet ended is still the most present thing in the feed, not a past one.
    [Fact]
    public void BookingRow_ClassInProgress_CarriesNoPastMark()
    {
        var booking = new TenantBookingView(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Ранкова Hatha",
            DateTimeOffset.UtcNow.AddMinutes(-10), "Confirmed", DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddMinutes(50));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, new BookingFeedItem(booking, "Дарія Коваль · Confirmed", "Ранкова Hatha")));

        Assert.Empty(cut.FindAll(".fc-past-label"));
    }

    // #5700 — a booking whose slot was deleted must not render a mark derived from the request time
    // (always in the past); it says nothing rather than something it cannot know.
    [Fact]
    public void BookingRow_DeletedSlot_CarriesNoPastMark_RatherThanOneDerivedFromTheRequestTime()
    {
        var booking = new TenantBookingView(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", null,
            null, "Confirmed", DateTimeOffset.UtcNow.AddDays(-30));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, new BookingFeedItem(booking, "Дарія Коваль · Confirmed", "Class no longer exists")));

        Assert.Empty(cut.FindAll(".fc-past-label"));
    }

    // #5735 — a cancelled booking never took place, so a class end time in the past is not this row's
    // ending: it has none to report. ContextLine already carries «Скасовано» (BookingsFeedSource); the
    // past-mark rendering «Відбулося» alongside it read as two conflicting tenses on the same row.
    [Fact]
    public void BookingRow_Cancelled_CarriesNoPastMark_EvenWhenTheClassHasEnded()
    {
        var booking = new TenantBookingView(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Ранкова Hatha",
            DateTimeOffset.UtcNow.AddDays(-2), "Cancelled", DateTimeOffset.UtcNow.AddDays(-3),
            DateTimeOffset.UtcNow.AddDays(-2).AddMinutes(60));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, new BookingFeedItem(booking, "Дарія Коваль · Скасовано", "Ранкова Hatha")));

        Assert.Empty(cut.FindAll(".fc-past-label"));
    }

    // The positive path the cancelled-row test above needs to mean anything: a booking that was never
    // cancelled still carries the mark once its class has ended, so the #5735 guard suppresses the mark
    // for the cancelled case specifically and is not just accidentally always-false.
    [Fact]
    public void BookingRow_Confirmed_CarriesThePastMark_OnceTheClassHasEnded()
    {
        var booking = new TenantBookingView(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Ранкова Hatha",
            DateTimeOffset.UtcNow.AddDays(-2), "Confirmed", DateTimeOffset.UtcNow.AddDays(-3),
            DateTimeOffset.UtcNow.AddDays(-2).AddMinutes(60));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, new BookingFeedItem(booking, "Дарія Коваль · Confirmed", "Ранкова Hatha")));

        Assert.Single(cut.FindAll(".fc-past-label"));
    }

    // #5735 — mirrors the booking fix in the sibling «Черга» cell: an entry the client was removed from
    // never queued through to anything, so a class end time in the past is not this row's ending either.
    // WaitlistFeedSource's ContextLine already carries the status word for every non-Queued entry.
    [Fact]
    public void WaitlistRow_Removed_CarriesNoPastMark_EvenWhenTheClassHasEnded()
    {
        var entry = new WaitlistRowView(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Ранкова Hatha",
            DateTimeOffset.UtcNow.AddDays(-2), "Removed", Position: 1, DateTimeOffset.UtcNow.AddDays(-3),
            ClassEndUtc: DateTimeOffset.UtcNow.AddDays(-2).AddMinutes(60));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, new WaitlistFeedItem(entry, "Дарія Коваль · Видалено", "Ранкова Hatha")));

        Assert.Empty(cut.FindAll(".fc-past-label"));
    }

    // The positive path for the waitlist guard, mirroring BookingRow_Confirmed_CarriesThePastMark_....
    [Fact]
    public void WaitlistRow_Queued_CarriesThePastMark_OnceTheClassHasEnded()
    {
        var entry = new WaitlistRowView(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Дарія Коваль", "Ранкова Hatha",
            DateTimeOffset.UtcNow.AddDays(-2), "Queued", Position: 1, DateTimeOffset.UtcNow.AddDays(-3),
            ClassEndUtc: DateTimeOffset.UtcNow.AddDays(-2).AddMinutes(60));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, new WaitlistFeedItem(entry, "Дарія Коваль · У черзі", "Ранкова Hatha")));

        Assert.Single(cut.FindAll(".fc-past-label"));
    }

    private sealed record Projection(string Name, FeedItemKind Kind, bool Declares);

    private static IReadOnlyList<Projection> Projections() =>
        [.. typeof(IEventFeedItem).Assembly
            .GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IEventFeedItem).IsAssignableFrom(t))
            .Select(t => new Projection(t.Name, KindOf(t), DeclaresOwnSubjectIsEventInTime(t)))];

    // Kind is an instance member and these records have no parameterless constructor, so the value is
    // read off an UNINITIALIZED instance rather than a constructed one. Safe precisely here: every Kind
    // body in the codebase is `=> FeedItemKind.X`, a constant that touches no field. A projection that
    // started computing its kind from state would throw here rather than be silently guessed at, which is
    // the behaviour this probe wants.
    private static FeedItemKind KindOf(Type type) =>
        ((IFeedItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type)).Kind;

    // A type "declares" the member when its interface map routes SubjectIsEventInTime to a method the type
    // itself owns; a type that says nothing routes to the interface's own default implementation.
    private static bool DeclaresOwnSubjectIsEventInTime(Type type)
    {
        var map = type.GetInterfaceMap(typeof(IEventFeedItem));
        var index = Array.FindIndex(
            map.InterfaceMethods, m => m.Name == "get_" + nameof(IEventFeedItem.SubjectIsEventInTime));

        Assert.True(index >= 0, $"{type.Name} has no SubjectIsEventInTime in its interface map.");
        return map.TargetMethods[index].DeclaringType != typeof(IEventFeedItem);
    }
}
