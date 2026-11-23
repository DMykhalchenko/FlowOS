using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Booking;

/// <summary>
/// #4028 (child of the #3847 epic) — the booking/order pair, as ONE guard over EVERY terminal outcome
/// <c>Payment.cs</c> can raise, not just the two families each already guarded separately:
/// <see cref="SeatReleaseCoversEveryAbandonmentEventTests"/> (the no-money-collected half) and
/// <see cref="RefundOwedCoversEverySettlementOnVoidedOrderEventTests"/> (the money-landed half). Those two
/// prove their own family is wired correctly; neither one notices if a FIFTH family of terminal outcome
/// appeared and was never assigned to either — this test is the union, so that gap has nowhere to hide.
///
/// <para><b>Derived from code, not hand-maintained</b> — same discipline as every sibling guard in this
/// namespace and as <c>PaymentOutcomeConsumerCensusTests</c> (which runs the same classification across
/// all three subjects; this test is that census's Booking column, kept true by mutation rather than by a
/// JSON diff, in the sibling-guard shape the epic's acceptance criteria names explicitly). The row set
/// comes from parsing <c>Payment.cs</c> for every transition that lands the aggregate in one of its seven
/// terminal statuses. Each row is then either a registered consumer (Booking-subject or the
/// subject-agnostic <c>*OnVoidedOrderHandler</c> family) or an entry in <see cref="Classifications"/>
/// explaining why booking needs none — never silently neither.</para>
/// </summary>
public sealed class BookingPaymentOutcomeCoverageTests
{
    private const string EventsNamespace = "FlowOS.Modules.Payments.Domain.Events.";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string PaymentAggregate =
        Path.Combine(RepoRoot, "src/Modules/Payments/FlowOS.Modules.Payments.Domain/Aggregates/Payment.cs");

    private static readonly string WebRoot = Path.Combine(RepoRoot, "src/Web/FlowOS.Web");

    private static readonly string ProgramFile = Path.Combine(RepoRoot, "src/Web/FlowOS.Web/Program.cs");

    /// <summary>
    /// Every terminal outcome that booking does NOT need a registered consumer for, and why — mirrors the
    /// Booking column of <c>PaymentOutcomeConsumerCensusTests.Classifications</c>. A stale entry here (one
    /// that a consumer now covers) fails just as loudly as a missing one, so this dictionary cannot drift
    /// from the code the way a prose list could.
    /// </summary>
    private static readonly Dictionary<string, string> Classifications = new()
    {
        // Owner ruling on #3845, enforced by
        // SeatReleaseCoversEveryAbandonmentEventTests.NoRefusalEvent_ReleasesTheSeatDirectly: a refusal
        // starts the grace window instead of releasing the seat directly, so PaymentAbandonmentLapsed (not
        // the refusal itself) is the registered consumer's event.
        ["PaymentFailed"] = "grace window — see SeatReleaseCoversEveryAbandonmentEventTests",
        ["MonobankPaymentFailed"] = "grace window — see SeatReleaseCoversEveryAbandonmentEventTests",
        ["PosChargeFailed"] = "grace window — see SeatReleaseCoversEveryAbandonmentEventTests",

        // #3913 (resolved, justified absence) — a host-/client-facing bookkeeping fact read directly off
        // the queried Payment row/DTO (PaymentDetail.razor, BookingPage.razor), not something pushed to a
        // consumer. Full reasoning in docs/domain/events.md and docs/patterns/payment-patterns.md →
        // Refund lifecycle.
        ["PaymentRefundOwed"] = "#3913 — read directly off Payment (PaymentDetail.razor)",
        ["PaymentRefunded"] = "#3913 — read directly off Payment (PaymentDetail.razor, BookingPage.razor)",
        ["PaymentRefundedManually"] = "#3913 — same RefundedAt read path as PaymentRefunded",
        ["PaymentRefundRejected"] = "#3913 — charge row stays RefundOwed, same read path re-surfaces it",

        // A Refund-kind row completing is money leaving on a REVERSAL, not money funding the booking — the
        // subject-relevant fact is RefundOwed (classified above), not the reversal's own success.
        ["PaymentRefundConfirmed"] = "reversal of an earlier charge, not a subject-funding event",

        // #5060 — a late Monobank success superseding an earlier Failed lands the row RefundOwed, same as
        // any other settled-but-owed row: read directly off Payment (PaymentDetail.razor), same path as
        // PaymentRefundOwed above. The seat was already released by the Failed callback's own consumer
        // (SeatReleaseOnPaymentAbandonmentHandler) and is not this event's to re-take.
        ["MonobankPaymentSettledAfterFailure"] = "#5060 — read directly off Payment, same RefundOwed read path",

        // #5886 — the LiqPay mirror of the entry directly above (same reasoning, other rail).
        ["LiqPayPaymentSettledAfterFailure"] = "#5886 — read directly off Payment, same RefundOwed read path",

        // D52-X17 (#11261) — «Зарахувати»: the host keeps a late payment that was already settled and owed back. The row leaves RefundOwed for Completed; the booking is checked live by the orchestration that calls it (HostPaymentClient)
        // and is untouched, and nothing is settled a second time, so no consumer of a first-time settlement may run.
        ["LateSettlementCredited"] = "D52-X17 — the host keeps money already settled; the booking is checked live by the caller and untouched",
    };

    /// <summary>
    /// The whole point: every terminal outcome is either covered by a registered Booking (or
    /// order-level-defensive) consumer, or has a recorded reason it doesn't need one. Neither is optional —
    /// a new terminal transition with no entry in either bucket fails this on the commit that adds it.
    /// </summary>
    [Fact]
    public void EveryTerminalOutcome_IsEitherCoveredOrClassifiedForBooking()
    {
        var events = TerminalOutcomeEvents();
        var covered = RegisteredBookingConsumerEventTypes(events.Keys.ToHashSet());

        var uncoveredWithoutClassification = new List<string>();
        var staleClassifications = new List<string>();

        foreach (var qualifiedEvent in events.Keys)
        {
            var shortName = qualifiedEvent[EventsNamespace.Length..];
            var isCovered = covered.Contains(qualifiedEvent);
            var isClassified = Classifications.ContainsKey(shortName);

            if (!isCovered && !isClassified)
                uncoveredWithoutClassification.Add(shortName);

            if (isCovered && isClassified)
                staleClassifications.Add(shortName);
        }

        Assert.True(uncoveredWithoutClassification.Count == 0,
            "New booking-order terminal outcome with no registered consumer and no entry in " +
            $"Classifications — wire a consumer or record why not: {string.Join(", ", uncoveredWithoutClassification)}");

        Assert.True(staleClassifications.Count == 0,
            "Classification(s) here are stale — a consumer now covers an outcome this test still marks as " +
            $"absent. Remove the entry: {string.Join(", ", staleClassifications)}");
    }

    // The guard's own control: a parse that silently matched nothing (or a consumer scan that silently
    // found no registrations) would let the assertion above pass vacuously and keep passing through the
    // very defect it exists for — same discipline as every sibling guard in this namespace.
    [Fact]
    public void TheParse_FindsAllSeventeenKnownTerminalTransitions()
    {
        var events = TerminalOutcomeEvents();

        Assert.Equal(17, events.Count);
        Assert.Contains(EventsNamespace + "PaymentExpired", events.Keys);
        Assert.Contains(EventsNamespace + "PaymentAbandonmentLapsed", events.Keys);
        Assert.Contains(EventsNamespace + "PaymentCompleted", events.Keys);
        Assert.Contains(EventsNamespace + "PaymentAccepted", events.Keys);

        var covered = RegisteredBookingConsumerEventTypes(events.Keys.ToHashSet());
        Assert.NotEmpty(covered);
        Assert.Contains(EventsNamespace + "PaymentExpired", covered);
        Assert.Contains(EventsNamespace + "PaymentCompleted", covered);
    }

    /// <summary>
    /// Every event raised by a Payment.cs transition that lands the aggregate in one of its seven terminal
    /// statuses, mapped from the transition body — same parse as
    /// <c>PaymentOutcomeConsumerCensusTests.TerminalOutcomeEvents</c>. <c>LapseAfterFailure</c> is the one
    /// exception the regex cannot see: it never reassigns <c>Status</c> (it stays <c>Failed</c> by
    /// construction — see its own guard, <c>if (Status != PaymentStatus.Failed)</c>), so it is included
    /// explicitly rather than silently dropped.
    /// </summary>
    private static Dictionary<string, string> TerminalOutcomeEvents()
    {
        const string TerminalStatuses = "Completed|Accepted|Failed|Expired|RefundOwed|Refunded|RefundFailed";

        var source = File.ReadAllText(PaymentAggregate);
        var events = new Dictionary<string, string>();

        foreach (var body in TransitionBodies(source))
        {
            var statusMatch = Regex.Match(body, @"Status = PaymentStatus\.(\w+)\b");
            var status = statusMatch.Success ? statusMatch.Groups[1].Value : null;

            if (status is null && body.StartsWith("LapseAfterFailure", StringComparison.Ordinal))
                status = "Failed";

            if (status is null || !Regex.IsMatch(status, $"^({TerminalStatuses})$"))
                continue;

            foreach (Match raised in Regex.Matches(body, @"_events\.Add\(new (\w+)\("))
                events[EventsNamespace + raised.Groups[1].Value] = status;
        }

        return events;
    }

    // Split on the member declarations rather than brace-matching: Payment.cs declares one public void
    // transition per outcome, and each raises its event(s) in its own body.
    private static IEnumerable<string> TransitionBodies(string source)
        => Regex.Split(source, @"\n    public void ").Skip(1);

    /// <summary>
    /// Every <paramref name="terminalEvents"/> event type reached by a registered consumer that counts as
    /// booking coverage: either a handler filed under <c>Booking/</c> (the abandonment-release family) or
    /// the subject-agnostic <c>*OnVoidedOrderHandler</c> family (the settlement family — it covers booking
    /// defensively regardless of which subject convention produced the order). Only registrations in
    /// Program.cs count; an unregistered handler subscribes to nothing however complete it looks in the
    /// folder — and a registration whose class file is missing fails loudly instead of being skipped,
    /// which is the second mutation this guard is built to catch.
    /// </summary>
    private static HashSet<string> RegisteredBookingConsumerEventTypes(HashSet<string> terminalEvents)
    {
        var program = ProgramWithoutComments();
        var covered = new HashSet<string>();

        foreach (Match registration in Regex.Matches(program, @"AddScoped<IOutboxEventHandler,\s*([\w.]+)>\(\)"))
        {
            var qualified = registration.Groups[1].Value;
            var handler = qualified[(qualified.LastIndexOf('.') + 1)..];

            var file = Directory.EnumerateFiles(WebRoot, "*.cs", SearchOption.AllDirectories)
                .FirstOrDefault(f => Regex.IsMatch(File.ReadAllText(f), $@"\bclass {Regex.Escape(handler)}\b"));

            Assert.True(file is not null,
                $"{handler} is registered in Program.cs but its class file was not found under src/Web/FlowOS.Web.");

            var source = File.ReadAllText(file);
            // #4632 replaced the hand-typed string literal with typeof(X).FullName! for compile-time
            // safety; this regex reads the typeof(...) argument instead of a quoted string.
            var eventType = Regex.Match(source, @"EventType\s*=>\s*typeof\(([\w.]+)\)\.FullName!");

            // An abstract base (no EventType declaration of its own) is never registered directly, so a
            // miss here means this registration names something else entirely — fail loudly rather than
            // skip.
            Assert.True(eventType.Success, $"{handler} declares no EventType typeof(...) reference.");

            var raisedEvent = eventType.Groups[1].Value;
            if (!terminalEvents.Contains(raisedEvent))
                continue;

            var relativePath = Path.GetRelativePath(WebRoot, file).Replace('\\', '/');
            var isBookingSubject = relativePath.StartsWith("Booking/", StringComparison.Ordinal);
            var isOrderLevel = handler.EndsWith("OnVoidedOrderHandler", StringComparison.Ordinal);

            if (isBookingSubject || isOrderLevel)
                covered.Add(raisedEvent);
        }

        return covered;
    }

    /// <summary>
    /// Program.cs with comments removed, because a COMMENTED-OUT registration is not a registration and a
    /// regex over raw text cannot tell the difference — the same fix every sibling guard in this
    /// namespace already carries, after the mutation that left one of them green through exactly this.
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
