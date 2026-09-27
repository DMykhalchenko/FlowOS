using System.Text.RegularExpressions;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Tests.Architecture.Payments;

/// <summary>
/// #3830/#6426 — every way a membership purchase's payment can END WITHOUT MONEY must eventually abandon
/// the purchase and void the order it opened.
///
/// <para><b>By two routes, and which one is not arbitrary</b> (owner ruling on #6359, «Должен быть
/// повтор»). A TIMEOUT is abandonment — the client stopped — so <c>PaymentExpired</c> cancels the purchase
/// directly. A REFUSAL is not: the desk is reaching for the terminal again, so it starts a grace window,
/// and only <c>PaymentAbandonmentLapsed</c> — raised when that window runs out — cancels it. This is the
/// SAME shape <c>SeatReleaseCoversEveryAbandonmentEventTests</c> already enforces for Booking; #6426 ends
/// the deliberate divergence #3830 recorded ("a membership purchase is cancelled on the refusal itself,
/// because no seat is being held from anyone while the client retries") — once a retry means "start over
/// with a new purchase and order" instead of "another card", the cost of an immediate cancel became
/// symmetric with Booking's, and this guard now asserts the mirror rather than the divergence.</para>
///
/// <para>#3738 wired the cancellation to <c>PaymentFailed</c> and <c>PaymentExpired</c> directly — the
/// LiqPay refusal and the timer — while a declined Monobank charge (<c>MonobankPaymentFailed</c>) and a
/// refused POS charge (<c>PosChargeFailed</c>) raised their own events and drained to NO subscriber at
/// all (#3830 closed that gap the same, immediate way). #6426 moves all three refusal events off a direct
/// subscriber entirely, onto the shared lapse.</para>
///
/// <para><b>The surface, not a list of names</b> — same reasoning as the settlement guard. The expected set
/// is derived from <c>Payment.cs</c>: every transition that leaves the aggregate <c>Failed</c> or
/// <c>Expired</c> ends the attempt with no money, and the event it raises must either have a cancellation
/// subscriber that is REGISTERED, or (for a refusal) be reached only through the sweep that raises
/// <c>PaymentAbandonmentLapsed</c>. A sixth abandonment transition fails this test on the commit adding it.
/// </para>
///
/// <para><b>#5097 — derived from <see cref="EndsWithoutMoneyAttribute"/> via
/// <see cref="MoneyTransitionSurface"/> on both aggregates, not from a regex over source text.</b> Checked
/// for the same fragility the settlement guard broke on twice (#5084: a guard clause's polarity, and a
/// comment's placement relative to the method it describes) and fixed together with it, because both
/// derive the identical shape of surface from the identical aggregates.</para>
/// </summary>
public sealed class MembershipCancellationCoversEveryAbandonmentEventTests
{
    private const string EventsNamespace = "FlowOS.Modules.Payments.Domain.Events.";

    private const string ExpiredEvent = EventsNamespace + "PaymentExpired";
    private const string LapsedEvent = EventsNamespace + "PaymentAbandonmentLapsed";
    private const string UnattemptedEvent = EventsNamespace + "OrderAbandonedWithoutAttempt";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string WebPaymentsDir = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Payments");

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    /// <summary>
    /// Every cancellation route exists and is wired. Without this the "no refusal is subscribed" assertion
    /// below would pass on a codebase where the purchase is never cancelled at all.
    /// </summary>
    [Fact]
    public void EveryCancellationRoute_IsRegistered()
    {
        var subscribed = RegisteredCancellationHandlerEventTypes();

        Assert.Equal(
            new[] { LapsedEvent, ExpiredEvent, UnattemptedEvent }.OrderBy(e => e),
            subscribed.OrderBy(e => e));
    }

    /// <summary>
    /// No REFUSAL event is subscribed for a membership cancellation — the grace window is the ruling
    /// (#6426), and a handler added straight onto <c>PaymentFailed</c>/<c>MonobankPaymentFailed</c>/
    /// <c>PosChargeFailed</c> is exactly the mistake this test exists to catch.
    /// </summary>
    [Fact]
    public void NoRefusalEvent_CancelsThePurchaseDirectly()
    {
        // Payment-only, deliberately not the Order-unioned set below: OrderAbandonedWithoutAttempt (#3988)
        // is its own route with its own subscriber (UnattemptedEvent), not a "refusal" in this sense — an
        // attempt that never began was never refused.
        var refusals = MoneyTransitionSurface.AbandonmentEvents(typeof(Payment)).Where(e => e != ExpiredEvent).ToList();
        var subscribed = RegisteredCancellationHandlerEventTypes();

        // The control for this test's own premise: if the parse found no refusals, the assertion below
        // would hold vacuously and keep holding through anything.
        Assert.NotEmpty(refusals);

        foreach (var refusal in refusals)
            Assert.DoesNotContain(refusal, subscribed);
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

        // #3988 — the Order-sourced half. Its own control, and not a formality: this reads a different
        // type with a different shape (an EndsWithoutMoney attribute keyed on the lapse marker, not on a
        // status enum), so a change that silently stopped it matching would restore the exact blindness
        // the widening removed, while the four asserts above kept the test green and reassuring.
        Assert.Contains(UnattemptedEvent, abandonmentEvents);

        // The negative half for that source: voiding an order is a subscriber's CONSEQUENCE, not an
        // announcement of abandonment. Order.Void carries ExemptFromMoneyTransitionCoverage rather than
        // EndsWithoutMoney for exactly this reason — asserted so re-attributing it cannot silently erode
        // the distinction into "any Order event counts".
        Assert.DoesNotContain(EventsNamespace + "OrderVoided", abandonmentEvents);

        // The negative half of the control. MarkRefundRejected is also a settlement attempt that failed —
        // but on a Refund-kind row, where the money was going OUT: the client keeps the membership the
        // original charge bought, and cancelling their purchase because a refund could not be paid would
        // destroy the record of what they hold. It lands in its own status (RefundFailed) rather than
        // Failed and carries ExemptFromMoneyTransitionCoverage rather than EndsWithoutMoney, which is what
        // keeps it out — asserted here so re-attributing it cannot pull it in silently.
        Assert.DoesNotContain(EventsNamespace + "PaymentRefundRejected", abandonmentEvents);
    }

    /// <summary>
    /// Every event meaning "this obligation ended with no money", from BOTH aggregates that can say it.
    /// </summary>
    /// <remarks>
    /// #3988 widened this from Payment alone, and the reason is the defect it missed. This guard read
    /// "every way a payment can end without money" — which is true of every transition it enumerates, and
    /// silent about an attempt that NEVER BEGAN. A checkout refused before the payment row was created
    /// leaves no row for any predicate over <c>Payment</c> to be true of, so the purchase stayed
    /// <c>Requested</c> and its order live, and this test was green throughout — by construction, exactly
    /// as <see cref="MembershipGrantCoversEverySettlementEventTests"/> was green through #3830.
    /// <para>The lesson is the one that keeps recurring here: a guard derived from ONE aggregate's surface
    /// can only ever ask "did we handle every way THIS thing goes wrong", never "is this the only thing
    /// that can go wrong". Order is now the second source, and a third abandonment-shaped aggregate would
    /// need the same treatment.</para>
    /// </remarks>
    private static HashSet<string> AbandonmentEventsRaisedByPaymentAggregate()
    {
        var events = MoneyTransitionSurface.AbandonmentEvents(typeof(Payment));
        events.UnionWith(AbandonmentEventsRaisedByOrderAggregate());
        return events;
    }

    /// <summary>
    /// The Order side: <c>LapseWithoutAttempt</c>, the transition that records the attempt-lapse marker,
    /// carries <see cref="EndsWithoutMoneyAttribute"/> — Order has no status enum, so this is the same
    /// declaration this guard reads on Payment, not a status check keyed on a different shape.
    /// <para><c>Void</c> is deliberately NOT in scope: it is the CONSEQUENCE a subscriber applies after
    /// deciding, not an announcement that something was abandoned, and folding it in here would demand a
    /// cancellation subscriber for every ordinary membership void — which is why it carries
    /// <c>ExemptFromMoneyTransitionCoverage</c> instead.</para>
    /// </summary>
    private static HashSet<string> AbandonmentEventsRaisedByOrderAggregate()
        => MoneyTransitionSurface.AbandonmentEvents(typeof(Order));

    /// <summary>
    /// The event types actually SUBSCRIBED for a membership-purchase cancellation — read from each
    /// <c>MembershipPurchaseCancellationHandler</c> subclass, and counted only when Program.cs registers it.
    /// An unregistered subclass is not a subscriber, however complete it looks in the folder.
    /// </summary>
    private static HashSet<string> RegisteredCancellationHandlerEventTypes()
    {
        var program = ProgramWithoutComments();
        var subscribed = new HashSet<string>();

        foreach (var file in Directory.EnumerateFiles(WebPaymentsDir, "*.cs"))
        {
            var source = File.ReadAllText(file);

            var declaration = Regex.Match(source, @"class (\w+) : MembershipPurchaseCancellationHandler\b");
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
    /// Program.cs with line comments removed, because a COMMENTED-OUT registration is not a registration
    /// and a regex over raw text cannot tell the difference. Found by mutation-checking this very guard:
    /// commenting a subscriber out left it green, which is the failure mode it exists to prevent.
    /// Truncating at <c>//</c> can only ever hide a real registration, never invent one — so the worst
    /// this can do is fail loudly, which is the safe direction for a guard.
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
