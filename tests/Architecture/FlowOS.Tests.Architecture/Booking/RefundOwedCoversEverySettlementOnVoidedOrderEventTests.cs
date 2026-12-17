using System.Text.RegularExpressions;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Tests.Architecture.Payments;
using FlowOS.Tests.Architecture.Web;

namespace FlowOS.Tests.Architecture.Booking;

/// <summary>
/// #3910 — every payment transition that lands money on the aggregate (Completed/Accepted) must have a
/// registered consumer that checks whether the order it settled is still standing, so money arriving after
/// the order was voided is recorded as owed back rather than silently kept.
///
/// <para>The mirror of <see cref="MembershipCancellationCoversEveryAbandonmentEventTests"/> and
/// <see cref="SeatReleaseCoversEveryAbandonmentEventTests"/>, on the opposite half of <c>Payment.cs</c>:
/// those two guard the transitions that end an attempt with NO money collected; this one guards the
/// transitions that end it WITH money collected, against
/// <see cref="PaymentRefundOwedOnSettlementOfVoidedOrderHandler"/> — the booking-order pair named in
/// #3847's "К заведению" list. Filed because today's four subclasses happen to match the four
/// money-received transitions in the aggregate, but nothing enforced that; a fifth such transition (or a
/// new provider) drained to no subscriber the way #3639 did for abandonment.</para>
///
/// <para><b>The surface, not a list of names.</b> The expected set is derived from <c>Payment.cs</c>: every
/// transition that leaves the aggregate <c>Completed</c> or <c>Accepted</c> AND moves money IN. A refund
/// settling (<c>MarkRefundConfirmed</c>) also lands in <c>Completed</c>, but on a Refund-kind row — money
/// going OUT, long after the class was paid for — and is excluded the same way the abandonment guards
/// exclude <c>PaymentRefundRejected</c>: by reading the row's own guard clause, not by naming the
/// method.</para>
///
/// <para><b>The clause's POLARITY is the discriminator, not the words in it (#5084).</b> This said
/// "the row's own <c>SettlementKind.Refund</c> guard clause" and matched exactly that — any mention of the
/// name. It held only while every mention in a transition body happened to be
/// <c>Kind is not SettlementKind.Refund</c>, i.e. "refuse anything that is NOT a refund". The moment
/// <c>Accept</c> gained the opposite clause — <c>Kind is SettlementKind.Refund</c>, refusing a refund row
/// so a refund attempt cannot be marked as money received — the guard read that refusal as proof that
/// <c>Accept</c> HAD BECOME a refund transition, dropped it from the surface, and failed a correct change.
/// A transition that REQUIRES a refund row is a refund transition; one that REFUSES one is a charge
/// transition defending itself.</para>
///
/// <para><b>#5097 — the surface is no longer read from source text at all.</b> Both failure shapes above
/// were failures of TEXT: a guard clause's wording, and a comment's placement relative to the method it
/// describes. Neither shape can recur once the discriminator is <see cref="SettlesMoneyInAttribute"/>,
/// compiled metadata on the transition itself, read via <see cref="MoneyTransitionSurface"/> — a rewording
/// of <c>Accept</c>'s guard clause or a comment placed anywhere near it changes nothing this guard reads.
/// <c>Payment.cs</c> itself is the demonstration: <c>Accept</c> carries the very
/// <c>Kind is SettlementKind.Refund</c> guard that broke the old regex, and is still correctly in the
/// settlement surface below, because the attribute — not the clause — is what is read. Program.cs is
/// still read as source, so its comment-stripping stays.</para>
/// </summary>
public sealed class RefundOwedCoversEverySettlementOnVoidedOrderEventTests
{
    private const string EventsNamespace = "FlowOS.Modules.Payments.Domain.Events.";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string WebPaymentsDir = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Payments");

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    [Fact]
    public void EverySettlementEvent_HasARegisteredVoidedOrderConsumer()
    {
        var settlementEvents = SettlementEventsRaisedByPaymentAggregate();
        var subscribed = RegisteredVoidedOrderHandlerEventTypes();

        // Both directions. A missing subscriber is #3910's own concern; a subscriber for an event no
        // money-received transition raises is a handler waiting for something that will never arrive.
        Assert.Equal(settlementEvents.OrderBy(e => e), subscribed.OrderBy(e => e));
    }

    // The guard's own control: a reflection pass that silently found nothing would let the assertion above
    // pass vacuously and keep passing through the very defect it exists for.
    [Fact]
    public void TheAggregateParse_FindsTheKnownSettlementTransitions()
    {
        var settlementEvents = SettlementEventsRaisedByPaymentAggregate();

        Assert.Contains(EventsNamespace + "PaymentCompleted", settlementEvents);
        Assert.Contains(EventsNamespace + "PaymentAccepted", settlementEvents);
        Assert.Contains(EventsNamespace + "MonobankPaymentCompleted", settlementEvents);
        Assert.Contains(EventsNamespace + "PosChargeCompleted", settlementEvents);

        // The negative half of the control. MarkRefundConfirmed also lands the aggregate in Completed —
        // but on a Refund-kind row, where the money is going OUT to reverse an earlier charge, not landing
        // for the first time. It carries ExemptFromMoneyTransitionCoverage rather than SettlesMoneyIn,
        // which is what keeps it out here — asserted so re-attributing it cannot pull it in silently.
        Assert.DoesNotContain(EventsNamespace + "PaymentRefundConfirmed", settlementEvents);
    }

    /// <summary>
    /// Every event raised by a transition that lands money IN on the aggregate for the first time — read
    /// from <see cref="SettlesMoneyInAttribute"/> via <see cref="MoneyTransitionSurface"/>, not parsed from
    /// source. A refund transition also reaches <c>Completed</c> but is excluded — see the class remarks.
    /// </summary>
    private static HashSet<string> SettlementEventsRaisedByPaymentAggregate()
        => MoneyTransitionSurface.SettlementEvents(typeof(Payment));

    /// <summary>
    /// The event types actually SUBSCRIBED for a voided-order refund-owed check — read from each
    /// <c>PaymentRefundOwedOnSettlementOfVoidedOrderHandler</c> subclass, and counted only when Program.cs
    /// registers it. An unregistered subclass is not a subscriber, however complete it looks in the folder.
    /// </summary>
    private static HashSet<string> RegisteredVoidedOrderHandlerEventTypes()
    {
        var program = WithoutComments(ProgramFile);
        var subscribed = new HashSet<string>();

        foreach (var file in Directory.EnumerateFiles(WebPaymentsDir, "*.cs"))
        {
            var source = File.ReadAllText(file);

            var declaration =
                Regex.Match(source, @"class (\w+) : PaymentRefundOwedOnSettlementOfVoidedOrderHandler\b");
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
    /// regex over raw text cannot tell the difference. Truncating at <c>//</c> can only ever hide a real
    /// registration, never invent one, so the worst this can do is fail loudly.
    /// </summary>
    // #5084 — this existed for Program.cs alone, and Payment.cs was parsed raw. That asymmetry is what
    // broke: prose ABOUT the refund guard reads to a regex exactly like the guard itself. Both sources go
    // through it now, because the reason applies to both and always did.
    private static string WithoutComments(string path)
    {
        // Block comments first, so a /* ... */ spanning a registration cannot survive the line pass.
        var source = Regex.Replace((path == ProgramFile ? CompositionRootText.Read(RepoRoot) : File.ReadAllText(path)), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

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
