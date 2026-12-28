using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FlowOS.Tests.Architecture.Web;

namespace FlowOS.Tests.Architecture.Payments;

/// <summary>
/// #3909 (child of the #3847 epic) — the census that ties the three per-corner guards
/// (<c>Booking.SeatReleaseCoversEveryAbandonmentEventTests</c>,
/// <c>MembershipCancellationCoversEveryAbandonmentEventTests</c>,
/// <c>MembershipGrantCoversEverySettlementEventTests</c>) into ONE matrix: every terminal
/// transition <c>Payment.cs</c> can raise, crossed with every subject a payment can fund (booking,
/// membership purchase, shop), classified as either a registered consumer or a justified/tracked absence.
///
/// <para><b>Derived from code, not hand-maintained</b> — same discipline as the three guards above. The
/// row set comes from parsing <c>Payment.cs</c> for every transition that lands the aggregate in one of
/// its seven terminal statuses (Completed, Accepted, Failed, Expired, RefundOwed, Refunded, RefundFailed);
/// the column set is the three subject-reference conventions that actually exist in the repo
/// (<c>BookingPaymentOrderId</c>, <c>MembershipPurchaseOrderId</c>, and, since #6088,
/// <c>ShopOrderPaymentOrderId</c>). A cell is <c>Consumer</c> when a registered <c>IOutboxEventHandler</c>
/// whose class lives under the subject's own folder/name reacts to that exact event;
/// <c>OrderLevelConsumer</c> when a subject-agnostic <c>*OnVoidedOrderHandler</c> reacts (the late-settlement-
/// after-void family #3910 is building a dedicated guard for); otherwise the cell needs an entry in
/// <see cref="Classifications"/> or this test fails naming the exact ungoverned cell.
///
/// <para><b>The matrix, as classified today</b> (✓ = Consumer, ⊙ = OrderLevelConsumer/defensive,
/// — = justified absence, # = tracked gap with its own issue):</para>
/// <code>
///                          Booking          MembershipPurchase   Shop                     WalkIn (#6362)
/// PaymentFailed            — (grace)        — (grace, #6426)     — (no reservation, #6088) — (nothing held)
/// MonobankPaymentFailed    — (grace)        — (grace, #6426)     — (no reservation, #6088) — (nothing held)
/// PosChargeFailed          — (grace)        — (grace, #6426)     — (no reservation, #6088) — (nothing held)
/// PaymentExpired           ✓                ✓                    — (no reservation, #6088) — (nothing held)
/// PaymentAbandonmentLapsed ✓                ✓ (#6426)            — (no reservation, #6088) — (nothing held)
/// PaymentCompleted         ⊙ (#3910)        ✓                    ⊙ (#3910)               ✓
/// PaymentAccepted          ⊙ (#3910)        ✓                    ⊙ (#3910)               ⊙ (desk: not a wake)
/// MonobankPaymentCompleted ⊙ (#3910)        ✓                    ⊙ (#3910)               ✓
/// PosChargeCompleted       ⊙ (#3910)        ✓                    ⊙ (#3910)               ✓
/// PaymentRefundOwed        — (read direct)  — (read direct)      — (read direct)         — (read direct)
/// PaymentRefunded          — (read direct)  — (read direct)      — (read direct)         — (read direct)
/// PaymentRefundedManually  — (read direct)  — (read direct)      — (read direct)         — (read direct)
/// PaymentRefundConfirmed   — (not a fund)   — (not a fund)       — (not a fund)          — (not a fund)
/// PaymentRefundRejected    — (read direct)  — (read direct)      — (read direct)         — (read direct)
/// MonobankPaymentSettledAfterFailure — (read direct, #5060) — (read direct, #5060) — (read direct, #5060) — (owed back)
/// LiqPayPaymentSettledAfterFailure — (read direct, #5886) — (read direct, #5886) — (read direct, #5886) — (owed back)
/// </code>
///
/// <para>This issue is the census only — it does not add missing consumers. #3910 (booking/order guard) is
/// still open; #3911 (shop audit) resolved by #6088, which wires Shop into the same
/// <c>OrderProvisioner</c>/<c>ShopOrderPaymentOrderId</c> convention Booking and Membership already use — a
/// shop order is <c>Confirmed</c> at placement rather than held behind an online payment, so it has no
/// reservation for a Failed/Expired/AbandonmentLapsed event to release, and #3910's generic
/// <c>*OnVoidedOrderHandler</c> family now legitimately covers it the same as Booking, since it reacts to any
/// voided Payments-module <c>Order</c> regardless of which subject provisioned it; #3913 (refund-lifecycle
/// audit) resolved as justified absence — all five refund events are host-/client-facing bookkeeping facts
/// read directly off the queried <c>Payment</c> row/DTO (<c>PaymentDetail.razor</c>, <c>BookingPage.razor</c>,
/// and the synchronous <c>SettleRefundCommand</c> return value, all subject-agnostic already), not events
/// anything needs pushed to it. Full reasoning per event in <c>docs/domain/events.md</c> and
/// <c>docs/patterns/payment-patterns.md</c> → <i>Refund lifecycle</i>. This test's job is to keep the matrix
/// honest as <c>Payment.cs</c> and <c>Program.cs</c> evolve, not to resolve the open questions itself.</para>
///
/// <para><b>#4026</b> — <see cref="EveryCell_IsEitherCoveredOrClassified"/> also derives the same matrix
/// as a committed, machine-readable <c>payment-outcome-consumer-census.generated.json</c> next to this
/// file, from the one parse above (never a second derivation). It ASSERTS the derived JSON matches the
/// committed copy rather than blind-writing it — a write-every-run would silently overwrite last-known-
/// good JSON with a wrong matrix on a failing run, the exact defect shape this census exists to prevent,
/// just moved into JSON. Run with <c>FLOWOS_REGENERATE_CENSUS=1</c> to regenerate and commit after an
/// intentional change. A future CI-gate task's job is then only "regenerate, `git diff --exit-code`",
/// rather than re-deriving the matrix itself. "Order" is deliberately not a fourth subject column: every
/// Payments-module <c>Order</c> exists only via <c>BookingPaymentOrderId</c>/<c>MembershipPurchaseOrderId</c>/
/// <c>ShopOrderPaymentOrderId</c> — there is no reachable code path that creates one for anything else — so
/// the epic's "ордер" already IS the <c>OrderLevelConsumer</c> column above, not a missing one.</para>
/// </summary>
public sealed class PaymentOutcomeConsumerCensusTests
{
    private const string EventsNamespace = "FlowOS.Modules.Payments.Domain.Events.";

    private const string Booking = "Booking";
    private const string Membership = "MembershipPurchase";
    private const string Shop = "Shop";
    private const string WalkIn = "WalkIn";
    private const string OrderLevel = "Order"; // subject-agnostic; covers all three subjects defensively

    private static readonly string[] Subjects = [Booking, Membership, Shop, WalkIn];

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string PaymentAggregate =
        Path.Combine(RepoRoot, "src/Modules/Payments/FlowOS.Modules.Payments.Domain/Aggregates/Payment.cs");

    private static readonly string WebRoot = Path.Combine(RepoRoot, "src/Web/FlowOS.Web");


    // #11154 — read once: a file-by-file search per registered handler made this class re-read the whole Web project some hundreds of times.
    private static readonly Lazy<(string Path, string Text)[]> WebSources = new(() =>
        [.. Directory.EnumerateFiles(WebRoot, "*.cs", SearchOption.AllDirectories).Select(f => (f, File.ReadAllText(f)))]);

    // #4026 — committed (not .tmp/) so a later CI-gate task can `git diff --exit-code` it across commits
    // instead of re-deriving the matrix itself.
    private static readonly string ArtifactFile = Path.Combine(
        RepoRoot,
        "tests/Architecture/FlowOS.Tests.Architecture/Payments/payment-outcome-consumer-census.generated.json");

    /// <summary>
    /// Every (event, subject) cell this census currently classifies as NOT covered by a registered
    /// consumer, with the reason visible right here — not only in an issue body. Every such cell in the
    /// live matrix must have an entry here, and every entry here must still correspond to an actually
    /// uncovered cell (a stale entry means a consumer was added and this doc/test fell out of sync).
    /// </summary>
    private static readonly Dictionary<(string Event, string Subject), string> Classifications = new()
    {
        // Refusal releases a booking seat only via the grace window (PaymentAbandonmentLapsed), never the
        // refusal event itself — owner ruling on #3845, enforced by
        // SeatReleaseCoversEveryAbandonmentEventTests.NoRefusalEvent_ReleasesTheSeatDirectly.
        [("PaymentFailed", Booking)] = "grace window — see SeatReleaseCoversEveryAbandonmentEventTests",
        [("MonobankPaymentFailed", Booking)] = "grace window — see SeatReleaseCoversEveryAbandonmentEventTests",
        [("PosChargeFailed", Booking)] = "grace window — see SeatReleaseCoversEveryAbandonmentEventTests",

        // #6426 — owner ruling on #6359 («Должен быть повтор»): a refusal now cancels a membership
        // purchase only via the grace window (PaymentAbandonmentLapsed), never the refusal event itself,
        // the same rule Booking already enforces above — see
        // MembershipCancellationCoversEveryAbandonmentEventTests.NoRefusalEvent_CancelsThePurchaseDirectly.
        [("PaymentFailed", Membership)] = "grace window — see MembershipCancellationCoversEveryAbandonmentEventTests, #6426",
        [("MonobankPaymentFailed", Membership)] = "grace window — see MembershipCancellationCoversEveryAbandonmentEventTests, #6426",
        [("PosChargeFailed", Membership)] = "grace window — see MembershipCancellationCoversEveryAbandonmentEventTests, #6426",

        // A Refund-kind row completing is money leaving on a REVERSAL, not money funding a subject — the
        // subject-relevant fact is RefundOwed (tracked separately, #3913), not the reversal's own success.
        [("PaymentRefundConfirmed", Booking)] = "reversal of an earlier charge, not a subject-funding event",
        [("PaymentRefundConfirmed", Membership)] = "reversal of an earlier charge, not a subject-funding event",

        // #3911 (audit, resolved) → #6088 (the wiring) — a shop order is Confirmed at placement, never
        // held behind an online payment the way a booking's seat or a membership grant is, so there is no
        // reservation for these five events to release. Not a grace-window shape either (Booking's grace
        // entries above): there is nothing pending to give a grace period TO. PaymentCompleted/Accepted/
        // MonobankPaymentCompleted/PosChargeCompleted are deliberately absent from this block — #6088 gave
        // Shop a real Payments-module Order via the same OrderProvisioner Booking and Membership use, so
        // #3910's generic *OnVoidedOrderHandler family now covers those four cells as OrderLevelConsumer,
        // same as Booking's own ⊙ cells.
        [("PaymentFailed", Shop)] = "no reservation to release — a shop order is Confirmed at placement, #6088",
        [("MonobankPaymentFailed", Shop)] = "no reservation to release — a shop order is Confirmed at placement, #6088",
        [("PosChargeFailed", Shop)] = "no reservation to release — a shop order is Confirmed at placement, #6088",
        [("PaymentExpired", Shop)] = "no reservation to release — a shop order is Confirmed at placement, #6088",
        [("PaymentAbandonmentLapsed", Shop)] = "no reservation to release — a shop order is Confirmed at placement, #6088",

        // #3913's reasoning, extended to Shop by #6088: PaymentDetail.razor and the other read paths are
        // already subject-agnostic — they read the Payment row/DTO directly and never branch on what
        // provisioned its Order, so a shop order's refund lifecycle surfaces through the exact same read
        // path Booking's and Membership's already do.
        [("PaymentRefundOwed", Shop)] = "#3913 — read directly off Payment (PaymentDetail.razor)",
        [("PaymentRefunded", Shop)] = "#3913 — read directly off Payment (PaymentDetail.razor, BookingPage.razor)",
        [("PaymentRefundedManually", Shop)] = "#3913 — same RefundedAt read path as PaymentRefunded",
        [("PaymentRefundConfirmed", Shop)] = "reversal of an earlier charge, not a subject-funding event",
        [("PaymentRefundRejected", Shop)] = "#3913 — charge row stays RefundOwed, same read path re-surfaces it",

        // #3913 (resolved, justified absence) — a host-/client-facing bookkeeping fact read directly off
        // the queried Payment row/DTO, not something pushed to a consumer: PaymentDetail.razor reads
        // RefundedAt/RefundOwedAt straight off the feed row (and gates its own settle action on
        // Status == RefundOwed, #3444); BookingPage.razor reads PaymentStatus.Refunded the same way. See
        // docs/domain/events.md and docs/patterns/payment-patterns.md → Refund lifecycle for the full
        // per-event reasoning.
        [("PaymentRefundOwed", Booking)] = "#3913 — read directly off Payment (PaymentDetail.razor)",
        [("PaymentRefundOwed", Membership)] = "#3913 — read directly off Payment (PaymentDetail.razor)",
        [("PaymentRefunded", Booking)] = "#3913 — read directly off Payment (PaymentDetail.razor, BookingPage.razor)",
        [("PaymentRefunded", Membership)] = "#3913 — read directly off Payment (PaymentDetail.razor, BookingPage.razor)",
        [("PaymentRefundedManually", Booking)] = "#3913 — same RefundedAt read path as PaymentRefunded",
        [("PaymentRefundedManually", Membership)] = "#3913 — same RefundedAt read path as PaymentRefunded",
        // The rejected attempt leaves the ORIGINAL charge row RefundOwed by construction (Payment.cs
        // MarkRefundRejected), so the same RefundOwedAt read path re-surfaces "still owed" — whether
        // resolved synchronously (host settle) or by ReconcileStuckRefundsCommand's background sweep.
        [("PaymentRefundRejected", Booking)] = "#3913 — charge row stays RefundOwed, same read path re-surfaces it",
        [("PaymentRefundRejected", Membership)] = "#3913 — charge row stays RefundOwed, same read path re-surfaces it",

        // #5060 — a late Monobank success superseding an earlier Failed callback lands the row RefundOwed,
        // same as any other settled-but-owed row: read directly off Payment (PaymentDetail.razor), same
        // path as PaymentRefundOwed above. The seat/membership-purchase compensation already fired on the
        // Failed callback's own consumer and is not this event's to re-take.
        [("MonobankPaymentSettledAfterFailure", Booking)] = "#5060 — read directly off Payment, same RefundOwed read path",
        [("MonobankPaymentSettledAfterFailure", Membership)] = "#5060 — read directly off Payment, same RefundOwed read path",
        [("MonobankPaymentSettledAfterFailure", Shop)] = "#5060 — read directly off Payment, same RefundOwed read path",

        // DEC-148 rule 2 (#6362) — a walk-in is ON the class already; nothing is held behind the payment, so a
        // refused, expired or lapsed attempt has nothing to release — the order simply stays owed, and the class
        // may be paid after it ends. PaymentAccepted is absent on purpose: the desk marker is covered by the
        // order-level family and deliberately NOT by the walk-in consumer (the conductor's word wakes nobody).
        [("PaymentFailed", WalkIn)] = "nothing held to release — a walk-in is on the class already, #6362",
        [("MonobankPaymentFailed", WalkIn)] = "nothing held to release — a walk-in is on the class already, #6362",
        [("PosChargeFailed", WalkIn)] = "nothing held to release — a walk-in is on the class already, #6362",
        [("PaymentExpired", WalkIn)] = "nothing held to release — a walk-in is on the class already, #6362",
        [("PaymentAbandonmentLapsed", WalkIn)] = "nothing held to release — a walk-in is on the class already, #6362",
        [("PaymentRefundOwed", WalkIn)] = "#3913 — read directly off Payment (PaymentDetail.razor); a wake is one-way, #6362",
        [("PaymentRefunded", WalkIn)] = "#3913 — read directly off Payment; a refund does not re-sleep a walk-in, #6362",
        [("PaymentRefundedManually", WalkIn)] = "#3913 — same RefundedAt read path as PaymentRefunded",
        [("PaymentRefundConfirmed", WalkIn)] = "reversal of an earlier charge, not a subject-funding event",
        [("PaymentRefundRejected", WalkIn)] = "#3913 — charge row stays RefundOwed, same read path re-surfaces it",
        [("MonobankPaymentSettledAfterFailure", WalkIn)] = "#5060 — lands RefundOwed: money owed back is not the walk-in's payment",
        [("LiqPayPaymentSettledAfterFailure", WalkIn)] = "#5886 — lands RefundOwed: money owed back is not the walk-in's payment",

        // #5886 — the LiqPay mirror of the three entries directly above (same reasoning, other rail).
        [("LiqPayPaymentSettledAfterFailure", Booking)] = "#5886 — read directly off Payment, same RefundOwed read path",
        [("LiqPayPaymentSettledAfterFailure", Membership)] = "#5886 — read directly off Payment, same RefundOwed read path",
        [("LiqPayPaymentSettledAfterFailure", Shop)] = "#5886 — read directly off Payment, same RefundOwed read path",

        // D52-X17 (#11261) — «Зарахувати»: the host keeps a late payment that was already settled and owed back (RefundOwed → Completed). Nothing is settled a second time, so no consumer of a first-time settlement runs; the subject
        // check (a booking still on the roster; a membership, a shop order and a walk-in are refused, D52-X17a) is HostPaymentClient.CreditLateSettlementAsync's, before the transition.
        [("LateSettlementCredited", Booking)] = "D52-X17 — the host keeps money already settled; the booking is checked live by the caller and untouched",
        [("LateSettlementCredited", Shop)] = "D52-X17a — refused by the caller; a shop order is refund-only",
        [("LateSettlementCredited", WalkIn)] = "D52-X17a — refused by the caller; a walk-in is refund-only",
    };

    /// <summary>
    /// The full matrix: every cell is either covered by a registered consumer or has an entry in
    /// <see cref="Classifications"/> explaining why not. A new terminal transition, a new subject
    /// convention, or a removed registration all show up here first — this is the test that turns a
    /// silent sixth gap into a named, failing assertion instead of a future incident.
    /// </summary>
    [Fact]
    public void EveryCell_IsEitherCoveredOrClassified()
    {
        var events = TerminalOutcomeEvents();
        var consumers = RegisteredTerminalOutcomeConsumers(events.Keys.ToHashSet());
        var consumersByEvent = consumers.ToLookup(c => c.EventType);

        var uncoveredWithoutClassification = new List<string>();
        var staleClassifications = new List<string>();
        var cells = new List<CensusCell>();

        foreach (var qualifiedEvent in events.Keys.OrderBy(e => e, StringComparer.Ordinal))
        {
            var shortName = qualifiedEvent[EventsNamespace.Length..];

            foreach (var subject in Subjects)
            {
                var direct = consumersByEvent[qualifiedEvent].FirstOrDefault(c => c.Subject == subject);

                // OrderLevel (the *OnVoidedOrderHandler family) fires for any Payments-module Order,
                // regardless of which subject provisioned it — Shop included, since #6088 wired Shop into
                // the same OrderProvisioner/ShopOrderPaymentOrderId convention Booking and Membership use.
                var orderLevel = consumersByEvent[qualifiedEvent].FirstOrDefault(c => c.Subject == OrderLevel);

                var covered = direct is not null || orderLevel is not null;
                var classified = Classifications.TryGetValue((shortName, subject), out var reason);

                if (!covered && !classified)
                    uncoveredWithoutClassification.Add($"{shortName} × {subject}");

                if (covered && classified)
                    staleClassifications.Add($"{shortName} × {subject}");

                var status = direct is not null ? CensusCellStatus.Consumer
                    : orderLevel is not null ? CensusCellStatus.OrderLevelConsumer
                    : classified ? CensusCellStatus.JustifiedAbsence
                    : CensusCellStatus.TrackedGap;

                cells.Add(new CensusCell(
                    shortName,
                    subject,
                    status,
                    (direct ?? orderLevel)?.Handler,
                    classified ? IssueNumber(reason) : null));
            }
        }

        AssertArtifactUpToDate(cells);

        Assert.True(uncoveredWithoutClassification.Count == 0,
            "New gap(s) with no registered consumer and no entry in Classifications — file a child issue " +
            $"against #3847 (or extend an existing one) and record it here: {string.Join(", ", uncoveredWithoutClassification)}");

        Assert.True(staleClassifications.Count == 0,
            "Classification(s) in this test are stale — a consumer now covers a cell this test still " +
            $"marks as absent. Remove the entry (and update the matrix doc comment): {string.Join(", ", staleClassifications)}");
    }

    private enum CensusCellStatus
    {
        Consumer,
        OrderLevelConsumer,
        JustifiedAbsence,
        TrackedGap,
    }

    private sealed record CensusCell(
        string Event,
        string Subject,
        CensusCellStatus Status,
        string? Consumer,
        string? Issue);

    // Most Classifications reasons name the governing issue as "#NNNN"; a handful (grace window, refund
    // read-path) don't have one because they're owner rulings enforced by a named sibling test instead —
    // Issue stays null for those rather than a fabricated number.
    private static string? IssueNumber(string? reason)
    {
        var match = reason is null ? null : Regex.Match(reason, @"#(\d+)");
        return match is { Success: true } ? match.Groups[1].Value : null;
    }

    private static readonly JsonSerializerOptions ArtifactOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    // Compares against the committed artifact rather than blind-writing it — a blind write during a
    // FAILING run (e.g. a real gap landed and TerminalOutcomeEvents/RegisteredTerminalOutcomeConsumers
    // now disagrees with Classifications) would silently overwrite the last-known-good, correctly
    // classified JSON with a wrong TrackedGap matrix while the test itself still reports the real
    // failure below — the exact "prose list goes stale silently" shape #4026 exists to prevent, just
    // moved from prose into JSON. Regenerate with FLOWOS_REGENERATE_CENSUS=1 and commit the result.
    private static void AssertArtifactUpToDate(List<CensusCell> cells)
    {
        var payload = new
        {
            generatedFrom = new[] { "Payment.cs", "Program.cs" },
            subjects = Subjects,
            cells,
        };

        var generated = JsonSerializer.Serialize(payload, ArtifactOptions) + "\n";

        if (Environment.GetEnvironmentVariable("FLOWOS_REGENERATE_CENSUS") == "1")
        {
            File.WriteAllText(ArtifactFile, generated);
            return;
        }

        var committed = File.Exists(ArtifactFile) ? File.ReadAllText(ArtifactFile) : null;

        // Compare with line endings normalized — no .gitattributes entry pins this file to LF, so a
        // clone with core.autocrlf=true checks it out as CRLF while this test always generates LF
        // in-memory. Without normalizing, that clone would fail here for a line-ending reason while the
        // message blames staleness (caught in review on PR #4034, flowos-ops).
        Assert.True(Normalize(committed) == Normalize(generated),
            $"{ArtifactFile} is stale relative to Payment.cs/Program.cs. Regenerate with " +
            "FLOWOS_REGENERATE_CENSUS=1 dotnet test --filter FullyQualifiedName~PaymentOutcomeConsumerCensusTests " +
            "and commit the result.");

        static string? Normalize(string? text) => text?.Replace("\r\n", "\n");
    }

    // The guard's own control: a parse that silently matched nothing (or a consumer scan that silently
    // found no registrations) would let the assertion above pass vacuously and keep passing through the
    // very defect it exists for — same discipline as every sibling guard's vacuous-parse control.
    [Fact]
    public void TheParse_FindsTheKnownTransitionsAndConsumers()
    {
        var events = TerminalOutcomeEvents();

        Assert.Equal(17, events.Count);
        Assert.Contains(EventsNamespace + "PaymentCompleted", events.Keys);
        Assert.Contains(EventsNamespace + "PaymentFailed", events.Keys);
        Assert.Contains(EventsNamespace + "PaymentExpired", events.Keys);
        Assert.Contains(EventsNamespace + "PaymentAbandonmentLapsed", events.Keys);
        Assert.Contains(EventsNamespace + "PaymentRefundOwed", events.Keys);
        Assert.Contains(EventsNamespace + "PaymentRefundConfirmed", events.Keys);
        Assert.Contains(EventsNamespace + "PaymentRefundRejected", events.Keys);

        var consumers = RegisteredTerminalOutcomeConsumers(events.Keys.ToHashSet());
        Assert.NotEmpty(consumers);
        Assert.Contains(consumers, c => c.Subject == Booking);
        Assert.Contains(consumers, c => c.Subject == Membership);
        Assert.Contains(consumers, c => c.Subject == WalkIn);
        Assert.Contains(consumers, c => c.Subject == OrderLevel);

        // The other half of the control, since #6088: Shop DOES now have a subject-reference convention
        // (ShopOrderPaymentOrderId) — if this ever goes missing, #3911's resolution and this census's
        // Shop column have gone stale together and need re-auditing, not silently passing as "still absent".
        Assert.True(
            WebSources.Value.Any(f => f.Text.Contains("ShopOrderPaymentOrderId", StringComparison.Ordinal)),
            "The ShopOrderPaymentOrderId subject-reference convention is gone — #3911's resolution (#6088) " +
            "and this census's Shop column need re-auditing together, not silently reading as still-unwired.");
    }

    /// <summary>
    /// Every event raised by a Payment.cs transition that lands the aggregate in one of its seven terminal
    /// statuses, mapped to the status name. <c>LapseAfterFailure</c> is the one exception the regex cannot
    /// see: it never reassigns <c>Status</c> (it stays <c>Failed</c> by construction — see its own guard,
    /// <c>if (Status != PaymentStatus.Failed)</c>), so it is included explicitly rather than silently
    /// dropped, the same way the sibling guards each carry one documented special case.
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
    // transition per outcome, and each raises its event(s) in its own body — same convention every sibling
    // guard in this file's namespace already relies on.
    private static IEnumerable<string> TransitionBodies(string source)
        => Regex.Split(source, @"\n    public void ").Skip(1);

    private sealed record RegisteredConsumer(string Handler, string EventType, string Subject);

    /// <summary>
    /// Every registered <see cref="IOutboxEventHandler"/> that reacts to one of <paramref name="terminalEvents"/>,
    /// with its subject inferred from its folder and class name — the same signals the task objective names,
    /// since <c>Payment</c> itself carries no subject-type field to read.
    /// </summary>
    private static List<RegisteredConsumer> RegisteredTerminalOutcomeConsumers(HashSet<string> terminalEvents)
    {
        var program = ProgramWithoutComments();
        var consumers = new List<RegisteredConsumer>();

        foreach (Match registration in Regex.Matches(program, @"AddScoped<IOutboxEventHandler,\s*([\w.]+)>\(\)"))
        {
            var qualified = registration.Groups[1].Value;
            var handler = qualified[(qualified.LastIndexOf('.') + 1)..];

            var declaration = new Regex($@"\bclass {Regex.Escape(handler)}\b");
            var (file, source) = WebSources.Value.FirstOrDefault(f => declaration.IsMatch(f.Text));

            Assert.True(file is not null,
                $"{handler} is registered in Program.cs but its class file was not found under src/Web/FlowOS.Web.");

            var eventType = Regex.Match(source, @"EventType\s*=>\s*typeof\(([\w.]+)\)\.FullName!");

            // An abstract base (no EventType declaration of its own) is never registered directly, so a
            // miss here means this registration names something else entirely — fail loudly rather than
            // skip. #4632 replaced the hand-typed string literal with typeof(X).FullName! for compile-time
            // safety; this regex reads the typeof(...) argument instead of a quoted string.
            Assert.True(eventType.Success, $"{handler} declares no EventType typeof(...) reference.");

            var raisedEvent = eventType.Groups[1].Value;
            if (!terminalEvents.Contains(raisedEvent))
                continue;

            consumers.Add(new RegisteredConsumer(handler, raisedEvent, InferSubject(handler, file)));
        }

        return consumers;
    }

    private static string InferSubject(string handler, string filePath)
    {
        var relativePath = Path.GetRelativePath(WebRoot, filePath).Replace('\\', '/');

        if (relativePath.StartsWith("Booking/", StringComparison.Ordinal))
            return Booking;

        if (handler.Contains("Membership", StringComparison.Ordinal))
            return Membership;

        if (handler.StartsWith("WalkIn", StringComparison.Ordinal))
            return WalkIn;

        // #9392 — a waiting shop order is confirmed by the money landing.
        if (handler.StartsWith("ShopOrderConfirm", StringComparison.Ordinal))
            return Shop;

        // PaymentCompletedOnVoidedOrderHandler and its three siblings react to money landing AFTER their
        // order was already voided — subject-agnostic by construction (they key off the Order, not off
        // which subject-reference convention produced it), which is exactly why #3910 is building a
        // dedicated surface-derived guard for this family rather than folding it into a subject folder.
        if (handler.EndsWith("OnVoidedOrderHandler", StringComparison.Ordinal))
            return OrderLevel;

        // A host-facing notification does not fulfil the subject — it tells a human about the outcome,
        // which is a different concern from "does the booking/membership/order reach a consistent state".
        // Returning a subject no cell ever checks for means these never count toward coverage.
        // #10568 — the payer's «Оплату отримано» tells the person who paid, the same kind of notification.
        if (handler.Contains("HostNotification", StringComparison.Ordinal) || handler.Contains("PayerNotification", StringComparison.Ordinal))
            return "Notification";

        // #3782 — OverSettledOrderOn*Handler: same shape as the HostNotification family above (tells a
        // human, does not move the order/booking/membership toward a consistent state) AND keys off the
        // Order's own balance rather than which subject-reference convention produced the settlement, same
        // as the *OnVoidedOrderHandler family. Either reason alone would exclude it from subject coverage.
        if (handler.StartsWith("OverSettledOrder", StringComparison.Ordinal))
            return "Notification";

        // #5886 — PaymentRefundOwedHostAlertHandler family: same shape as the HostNotification/
        // OverSettledOrder families above (tells a human money is owed back; the compensation already
        // happened on the Failed/cancellation event's own consumer, so this does not itself move the
        // booking/membership toward a consistent state).
        if (handler is "PaymentRefundOwedNotificationHandler"
            or "MonobankPaymentSettledAfterFailureHostAlertHandler"
            or "LiqPayPaymentSettledAfterFailureHostAlertHandler")
            return "Notification";

        // DEC-297 / #10532 — PaidGuestBookingLinkSmsOn*Handler texts a paid guest the link of their booking: it tells a person and moves no booking, membership or
        // order toward a consistent state, so like a notification it never counts toward subject coverage.
        if (handler.StartsWith("PaidGuestBookingLinkSms", StringComparison.Ordinal))
            return "Notification";

        throw new InvalidOperationException(
            $"{handler} reacts to a Payment terminal event but {nameof(InferSubject)} cannot classify its " +
            "subject from folder/name — add an explicit case here rather than let it silently miscount.");
    }

    /// <summary>
    /// Program.cs with comments removed, because a COMMENTED-OUT registration is not a registration and a
    /// regex over raw text cannot tell the difference — the same fix every sibling guard in this file's
    /// namespace already carries, after the mutation that left one of them green through exactly this.
    /// </summary>
    private static string ProgramWithoutComments()
    {
        var source = Regex.Replace(CompositionRootText.Read(RepoRoot), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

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
