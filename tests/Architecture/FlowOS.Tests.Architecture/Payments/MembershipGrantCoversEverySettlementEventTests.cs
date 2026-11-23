using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Payments;

/// <summary>
/// #3820 — every way money can LAND on a membership purchase must grant the membership.
///
/// <para>The defect this guard exists for shipped green through every other gate. #3737 wired
/// <c>MembershipOnPaymentCompletedHandler</c> to <c>PaymentCompleted</c> — the LiqPay settlement alone —
/// while <c>Payment</c> settles through four transitions raising four different events. A studio on
/// Monobank, a staff member recording cash, an in-person POS charge: the money landed, the outbox drained
/// the event to NO subscriber (which the drainer records as handled, deliberately, and says nothing about),
/// and the purchase stayed <c>Requested</c> forever with no membership and no error anywhere.</para>
///
/// <para><b>It enumerates the SURFACE, not a list of names.</b> Asserting "these four handlers exist" would
/// pass forever the day a fifth settlement transition is added — which is the whole failure mode, since
/// nothing at runtime distinguishes "no subscriber" from "nothing to do". So the expected set is derived
/// from <c>Payment.cs</c> itself: every method that puts the aggregate into <c>Completed</c> or
/// <c>Accepted</c> is a settlement, and the event it raises must have a grant subscriber that is REGISTERED.
/// A new settlement transition fails this test on the commit that adds it.</para>
/// </summary>
public sealed class MembershipGrantCoversEverySettlementEventTests
{
    private const string EventsNamespace = "FlowOS.Modules.Payments.Domain.Events.";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string PaymentAggregate =
        Path.Combine(RepoRoot, "src/Modules/Payments/FlowOS.Modules.Payments.Domain/Aggregates/Payment.cs");

    private static readonly string WebPaymentsDir = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Payments");

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    [Fact]
    public void EverySettlementEvent_HasARegisteredMembershipGrantHandler()
    {
        var settlementEvents = SettlementEventsRaisedByPaymentAggregate();
        var subscribed = RegisteredGrantHandlerEventTypes();

        // Both directions. A missing subscriber is #3820 itself; a subscriber for an event no settlement
        // raises is a handler waiting for something that will never arrive, which reads as coverage.
        Assert.Equal(settlementEvents.OrderBy(e => e), subscribed.OrderBy(e => e));
    }

    // The guard's own control: if this finds nothing, the test above passes vacuously and would keep
    // passing through the very defect it exists for. A parse that silently matched nothing is exactly how
    // an absence assertion lies.
    [Fact]
    public void TheAggregateParse_FindsTheKnownSettlementTransitions()
    {
        var settlementEvents = SettlementEventsRaisedByPaymentAggregate();

        Assert.Contains(EventsNamespace + "PaymentCompleted", settlementEvents);
        Assert.Contains(EventsNamespace + "PaymentAccepted", settlementEvents);
        Assert.Contains(EventsNamespace + "MonobankPaymentCompleted", settlementEvents);
        Assert.Contains(EventsNamespace + "PosChargeCompleted", settlementEvents);

        // The negative half of the control, and not a hypothetical: MarkRefundConfirmed also sets the row
        // to Completed, so the first version of this parse demanded a membership-grant subscriber for
        // PaymentRefundConfirmed — money going OUT, on a Refund-kind row that funds nothing. A guard that
        // over-matches gets an exclusion bolted on until it means nothing, so the boundary is asserted here.
        Assert.DoesNotContain(EventsNamespace + "PaymentRefundConfirmed", settlementEvents);
    }

    /// <summary>
    /// Every event raised by a transition that leaves the payment settled. A refund or failure transition
    /// raises its own events and is not money landing, so it is not in scope here.
    /// </summary>
    private static HashSet<string> SettlementEventsRaisedByPaymentAggregate()
    {
        var source = File.ReadAllText(PaymentAggregate);
        var events = new HashSet<string>();

        // Split on the member declarations rather than brace-matching: this file declares one public void
        // transition per settlement, and each raises its event in its own body.
        foreach (var body in Regex.Split(source, @"\n    public void ").Skip(1))
        {
            if (!Regex.IsMatch(body, @"Status = PaymentStatus\.(Completed|Accepted)\b"))
                continue;

            // A REFUND-kind row reaching Completed is money leaving, not landing (MarkRefundConfirmed):
            // it reverses a charge and funds no purchase. Recognised by the aggregate's own guard rather
            // than by the method's name, so a rename cannot quietly pull it back into scope.
            if (Regex.IsMatch(body, @"Kind is not SettlementKind\.Refund\b"))
                continue;

            // D52-X17 (#11261) — a transition whose only starting point is RefundOwed relabels money that ALREADY landed (CreditLateSettlement: the host keeps a late payment): the grant was decided when the money arrived,
            // so this is not a settlement for the grant to follow. Recognised by the aggregate's own guard, not by the method's name.
            if (Regex.IsMatch(body, @"Status != PaymentStatus\.RefundOwed\b"))
                continue;

            foreach (Match raised in Regex.Matches(body, @"_events\.Add\(new (\w+)\("))
                events.Add(EventsNamespace + raised.Groups[1].Value);
        }

        return events;
    }

    /// <summary>
    /// The event types actually SUBSCRIBED for a membership grant — read from each
    /// <c>MembershipGrantOnSettlementHandler</c> subclass, and counted only when Program.cs registers it.
    /// An unregistered subclass is not a subscriber, however complete it looks in the folder.
    /// </summary>
    private static HashSet<string> RegisteredGrantHandlerEventTypes()
    {
        var program = ProgramWithoutComments();
        var subscribed = new HashSet<string>();

        foreach (var file in Directory.EnumerateFiles(WebPaymentsDir, "*.cs"))
        {
            var source = File.ReadAllText(file);

            var declaration = Regex.Match(source, @"class (\w+) : MembershipGrantOnSettlementHandler\b");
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
    /// #3830 — Program.cs with line comments removed. A COMMENTED-OUT registration is not a registration,
    /// and a regex over raw text cannot tell the difference: mutation-checking the sibling guard by
    /// commenting a subscriber out left it GREEN, and this guard had the identical hole. Truncating at
    /// <c>//</c> can only hide a real registration, never invent one — the safe direction for a guard.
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
