using System.Text.RegularExpressions;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Tests.Architecture.Payments;

namespace FlowOS.Tests.Architecture.Booking;

/// <summary>
/// #3832 — every way a booking's payment can END WITHOUT MONEY must give the seat back to the class.
///
/// <para><b>By two routes, and which one is not arbitrary</b> (owner ruling on #3845). A TIMEOUT is
/// abandonment — the client stopped — so <c>PaymentExpired</c> releases the seat directly. A REFUSAL is
/// not: the client is standing at the checkout reaching for a second card, so it starts a grace window,
/// and only <c>PaymentAbandonmentLapsed</c> — raised by the sweep when that window runs out — releases the
/// seat. Subscribing a refusal directly is a defect in BOTH directions: it takes the seat from someone
/// actively paying, and it kills the retry (cancelling voids the order, and a voided order reads as
/// settled, so the next attempt is refused with <c>payment.order_already_settled</c>).</para>
///
/// <para>The mirror of <c>MembershipCancellationCoversEveryAbandonmentEventTests</c>, which is green
/// through all of this by construction: it enumerates the membership handlers, so the booking half was
/// invisible to it. Note the two modules deliberately DIVERGE here — a membership purchase is cancelled on
/// the refusal itself (#3830), because no seat is being held from anyone while the client retries.</para>
///
/// <para><b>The surface, not a list of names.</b> The abandonment set is derived from <c>Payment.cs</c>:
/// every transition that leaves the aggregate <c>Failed</c> or <c>Expired</c>. A fifth such transition
/// fails this test on the commit that adds it, whichever route its author then chooses for it.</para>
///
/// <para><b>#5097 — derived from <see cref="EndsWithoutMoneyAttribute"/> via
/// <see cref="MoneyTransitionSurface"/>, not from a regex over <c>Payment.cs</c> text.</b> The sibling
/// settlement guard broke twice on rewording (#5084: guard-clause polarity, and a comment's placement);
/// this guard reads the same shape of surface from the same aggregate and shared the same fragility, even
/// without a recorded instance of it breaking. Compiled metadata cannot be reworded or mis-placed the way
/// source text can.</para>
/// </summary>
public sealed class SeatReleaseCoversEveryAbandonmentEventTests
{
    private const string EventsNamespace = "FlowOS.Modules.Payments.Domain.Events.";

    private const string ExpiredEvent = EventsNamespace + "PaymentExpired";
    private const string LapsedEvent = EventsNamespace + "PaymentAbandonmentLapsed";

    /// <summary>
    /// #5566 — the third route, and the only one NOT raised by <c>Payment</c>. Every abandonment this file
    /// derives from the aggregate presupposes a payment row; a booking whose checkout never started has
    /// none, so its release is announced by <c>Order.LapseWithoutAttempt</c> instead. It is asserted here
    /// rather than derived, because the surface it comes from is a different aggregate.
    /// </summary>
    private const string UnattemptedEvent = EventsNamespace + "OrderAbandonedWithoutAttempt";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string PaymentAggregate =
        Path.Combine(RepoRoot, "src/Modules/Payments/FlowOS.Modules.Payments.Domain/Aggregates/Payment.cs");

    private static readonly string WebBookingDir = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Booking");

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    /// <summary>
    /// Every release route exists and is wired. Without this the "no refusal is subscribed" assertion below
    /// would pass on a codebase where the seat is never released at all — which is #3639, #3832 and #5566
    /// all three.
    /// </summary>
    [Fact]
    public void EveryReleaseRoute_IsRegistered()
    {
        var subscribed = RegisteredSeatReleaseHandlerEventTypes();

        Assert.Equal(
            new[] { LapsedEvent, ExpiredEvent, UnattemptedEvent }.OrderBy(e => e),
            subscribed.OrderBy(e => e));
    }

    /// <summary>
    /// No REFUSAL event is subscribed for a seat release — the grace window is the ruling, and a handler
    /// added straight onto <c>PaymentFailed</c> is exactly the mistake this test exists to catch.
    /// </summary>
    [Fact]
    public void NoRefusalEvent_ReleasesTheSeatDirectly()
    {
        var refusals = AbandonmentEventsRaisedByPaymentAggregate().Where(e => e != ExpiredEvent).ToList();
        var subscribed = RegisteredSeatReleaseHandlerEventTypes();

        // The control for this test's own premise: if the parse found no refusals, the assertion below
        // would hold vacuously and keep holding through anything.
        Assert.NotEmpty(refusals);

        foreach (var refusal in refusals)
            Assert.DoesNotContain(refusal, subscribed);
    }

    /// <summary>
    /// Every refusal is nonetheless REACHED — by the sweep, which is keyed on the status they all land in.
    /// This is the half that makes the previous test a routing rule rather than a licence to ignore them.
    /// </summary>
    [Fact]
    public void EveryRefusal_LandsInTheStatusTheGraceSweepReads()
    {
        var source = File.ReadAllText(PaymentAggregate);

        foreach (var body in TransitionBodies(source))
        {
            if (!Regex.IsMatch(body, @"Status = PaymentStatus\.Failed\b"))
                continue;

            // LapseAfterFailure requires Status == Failed and the sweep query filters on it, so a refusal
            // that landed anywhere else would raise its event to a subscriber that never sees the row.
            Assert.Matches(@"_events\.Add\(new \w+\(", body);
        }

        Assert.Contains("if (Status != PaymentStatus.Failed)", source);
        Assert.Contains("_events.Add(new PaymentAbandonmentLapsed(", source);
    }

    // The guard's own control: a reflection pass that silently found nothing would let the assertions
    // above pass vacuously and keep passing through the very defect they exist for.
    [Fact]
    public void TheAggregateParse_FindsTheKnownAbandonmentTransitions()
    {
        var abandonmentEvents = AbandonmentEventsRaisedByPaymentAggregate();

        Assert.Contains(EventsNamespace + "PaymentFailed", abandonmentEvents);
        Assert.Contains(ExpiredEvent, abandonmentEvents);
        Assert.Contains(EventsNamespace + "MonobankPaymentFailed", abandonmentEvents);
        Assert.Contains(EventsNamespace + "PosChargeFailed", abandonmentEvents);

        // The negative half of the control. MarkRefundRejected is also a settlement attempt that failed —
        // but on a Refund-kind row, where the money was going OUT: the class was paid for long before, and
        // there is no held seat to release. It lands in its own status (RefundFailed) rather than Failed
        // and carries ExemptFromMoneyTransitionCoverage rather than EndsWithoutMoney, which is what keeps
        // it out — asserted here so re-attributing it cannot pull it in silently.
        Assert.DoesNotContain(EventsNamespace + "PaymentRefundRejected", abandonmentEvents);
    }

    /// <summary>
    /// Every event raised by a transition that ends the payment attempt with no money collected — read
    /// from <see cref="EndsWithoutMoneyAttribute"/> via <see cref="MoneyTransitionSurface"/>, not parsed
    /// from source. A refund or settlement transition raises its own events and is not in scope here.
    /// </summary>
    private static HashSet<string> AbandonmentEventsRaisedByPaymentAggregate()
        => MoneyTransitionSurface.AbandonmentEvents(typeof(Payment));

    // Split on the member declarations rather than brace-matching: this file declares one public void
    // transition per outcome, and each raises its event in its own body.
    private static IEnumerable<string> TransitionBodies(string source)
        => Regex.Split(source, @"\n    public void ").Skip(1);

    /// <summary>
    /// The event types actually SUBSCRIBED for a seat release — read from each
    /// <c>SeatReleaseOnPaymentAbandonmentHandler</c> subclass, and counted only when Program.cs registers
    /// it. An unregistered subclass is not a subscriber, however complete it looks in the folder.
    /// </summary>
    private static HashSet<string> RegisteredSeatReleaseHandlerEventTypes()
    {
        var program = ProgramWithoutComments();
        var subscribed = new HashSet<string>();

        foreach (var file in Directory.EnumerateFiles(WebBookingDir, "*.cs"))
        {
            var source = File.ReadAllText(file);

            var declaration = Regex.Match(source, @"class (\w+) : SeatReleaseOnPaymentAbandonmentHandler\b");
            if (!declaration.Success)
                continue;

            var handler = declaration.Groups[1].Value;
            // #4632 replaced the hand-typed string literal with typeof(X).FullName! for compile-time
            // safety; this regex reads the typeof(...) argument instead of a quoted string.
            var eventType = Regex.Match(source, @"EventType => typeof\(([\w.]+)\)\.FullName!");

            Assert.True(eventType.Success, $"{handler} declares no EventType typeof(...) reference.");

            var registered = Regex.IsMatch(
                program, @"AddScoped<IOutboxEventHandler, [\w.]*\." + handler + @">\(\)");

            Assert.True(registered, $"{handler} exists but Program.cs never registers it — it subscribes to nothing.");

            subscribed.Add(eventType.Groups[1].Value);
        }

        return subscribed;
    }

    /// <summary>
    /// Program.cs with comments removed, because a COMMENTED-OUT registration is not a registration and a
    /// regex over raw text cannot tell the difference — the mutation that left the membership twin green
    /// until it was fixed there. Truncating at <c>//</c> can only ever hide a real registration, never
    /// invent one, so the worst this can do is fail loudly.
    /// </summary>
    private static string ProgramWithoutComments()
    {
        // Block comments first, so a /* ... */ spanning a registration cannot survive the line pass.
        var source = Regex.Replace(File.ReadAllText(ProgramFile), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        return string.Join('\n', source.Split('\n').Select(line =>
        {
            var comment = line.IndexOf("//", StringComparison.Ordinal);
            return comment < 0 ? line : line[..comment];
        }));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
