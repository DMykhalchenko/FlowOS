using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Payments;

/// <summary>
/// #3830 — every way a membership purchase's payment can END WITHOUT MONEY must abandon the purchase and
/// void the order it opened.
///
/// <para>The mirror of <see cref="MembershipGrantCoversEverySettlementEventTests"/>, and filed because that
/// guard is green through this defect by construction: it enumerates the transitions landing in
/// <c>Completed</c>/<c>Accepted</c>, so the failure half was invisible to it. #3738 wired the cancellation
/// to <c>PaymentFailed</c> and <c>PaymentExpired</c> — the LiqPay refusal and the timer — while a declined
/// Monobank charge (<c>MonobankPaymentFailed</c>) and a refused POS charge (<c>PosChargeFailed</c>) raised
/// their own events and drained to NO subscriber. The purchase stayed <c>Requested</c> forever, its order
/// stayed live naming a debt in every money view, and <c>ExpireStalePaymentsCommand</c> could not rescue it:
/// it sweeps <c>Pending</c> rows, and a refused one is <c>Failed</c>.</para>
///
/// <para><b>The surface, not a list of names</b> — same reasoning as the settlement guard. The expected set
/// is derived from <c>Payment.cs</c>: every transition that leaves the aggregate <c>Failed</c> or
/// <c>Expired</c> ends the attempt with no money, and the event it raises must have a cancellation
/// subscriber that is REGISTERED. A sixth abandonment transition fails this test on the commit adding it.
/// </para>
/// </summary>
public sealed class MembershipCancellationCoversEveryAbandonmentEventTests
{
    private const string EventsNamespace = "FlowOS.Modules.Payments.Domain.Events.";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string PaymentAggregate =
        Path.Combine(RepoRoot, "src/Modules/Payments/FlowOS.Modules.Payments.Domain/Aggregates/Payment.cs");

    private static readonly string WebPaymentsDir = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Payments");

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    [Fact]
    public void EveryAbandonmentEvent_HasARegisteredMembershipCancellationHandler()
    {
        var abandonmentEvents = AbandonmentEventsRaisedByPaymentAggregate();
        var subscribed = RegisteredCancellationHandlerEventTypes();

        // Both directions. A missing subscriber is #3830 itself; a subscriber for an event no abandonment
        // raises is a handler waiting for something that will never arrive, which reads as coverage.
        Assert.Equal(abandonmentEvents.OrderBy(e => e), subscribed.OrderBy(e => e));
    }

    // The guard's own control: a parse that silently matched nothing would let the assertion above pass
    // vacuously and keep passing through the very defect it exists for.
    [Fact]
    public void TheAggregateParse_FindsTheKnownAbandonmentTransitions()
    {
        var abandonmentEvents = AbandonmentEventsRaisedByPaymentAggregate();

        Assert.Contains(EventsNamespace + "PaymentFailed", abandonmentEvents);
        Assert.Contains(EventsNamespace + "PaymentExpired", abandonmentEvents);
        Assert.Contains(EventsNamespace + "MonobankPaymentFailed", abandonmentEvents);
        Assert.Contains(EventsNamespace + "PosChargeFailed", abandonmentEvents);

        // The negative half of the control. MarkRefundRejected is also a settlement attempt that failed —
        // but on a Refund-kind row, where the money was going OUT: the client keeps the membership the
        // original charge bought, and cancelling their purchase because a refund could not be paid would
        // destroy the record of what they hold. It lands in its own status (RefundFailed) rather than
        // Failed, which is what keeps it out — asserted here so a status rename cannot pull it in silently.
        Assert.DoesNotContain(EventsNamespace + "PaymentRefundRejected", abandonmentEvents);
    }

    /// <summary>
    /// Every event raised by a transition that ends the payment attempt with no money collected. A refund
    /// or settlement transition raises its own events and is not in scope here.
    /// </summary>
    private static HashSet<string> AbandonmentEventsRaisedByPaymentAggregate()
    {
        var source = File.ReadAllText(PaymentAggregate);
        var events = new HashSet<string>();

        // Split on the member declarations rather than brace-matching: this file declares one public void
        // transition per outcome, and each raises its event in its own body.
        foreach (var body in Regex.Split(source, @"\n    public void ").Skip(1))
        {
            if (!Regex.IsMatch(body, @"Status = PaymentStatus\.(Failed|Expired)\b"))
                continue;

            foreach (Match raised in Regex.Matches(body, @"_events\.Add\(new (\w+)\("))
                events.Add(EventsNamespace + raised.Groups[1].Value);
        }

        return events;
    }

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
            var eventType = Regex.Match(source, @"EventType => ""([^""]+)""");

            Assert.True(eventType.Success, $"{handler} declares no EventType literal.");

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
