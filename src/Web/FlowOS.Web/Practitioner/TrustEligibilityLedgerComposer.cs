// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;
using AttendanceActRole = FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole;
using AttendanceTrustSubjectRef = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef;
using PractitionerActRole = FlowOS.Modules.Practitioner.Domain.TrustLedger.ActRole;
using PractitionerTrustSubjectRef = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustSubjectRef;
using TrustActType = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustActType;
using TrustEdgeKind = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustEdgeKind;
using WeightConfigVersion = FlowOS.Modules.Practitioner.Domain.TrustLedger.WeightConfigVersion;

namespace FlowOS.Web.Practitioner;

// #4378 — composes Attendance's TrustEdgeEligibilityRaised into Practitioner's
// TrustLedger.AppendActEntry. Cross-module, so this lives in the Web composition root rather than
// either module's Application layer (AGENTS.md: no module references another module's internals).
//
// This is NOT an IOutboxEventHandler, deliberately — mirrors TrustReflectionClient's own
// AppendToTrustLedgerAsync (#1904 interim direct-call wiring). Inv 3
// (TrustLedgerGuardTests.AppendActEntry_HasOnlySanctionedParticipantInitiatedCallers) forbids a
// background/outbox caller from ever reaching AppendActEntry — an outbox consumer was tried and
// REJECTED for the sibling PorukaGranted wiring for exactly this reason (#4370, commit 97db675d).
// Every call into this composer must therefore originate from a participant-initiated request: the
// host's own seal ("Завершити"), a participant's own self-attest, or the host's own sealed-roster
// reopen (#4385 — the deferred-settlement trigger for a timeout-sealed occurrence's Teacher<->Host
// edge, which has no visiting student to raise it any other way) — never the background
// OccurrenceTimeoutService seal path, which must not call this (see AttendanceAdminClient /
// TrustReflectionClient call sites for why each qualifies).
internal static class TrustEligibilityLedgerComposer
{
    // Same pinned config version GrantPorukaHandler/TrustReflectionClient use for the current live
    // config (DEC-027 forward-only weighting).
    private const string WeightVersion = "neutral-v1";

    // #8662 — an edge is marked composed on its occurrence only once its append has TAKEN it: appended, or withheld
    // by the sanctioned weight rule. An infrastructure exception or any other domain refusal leaves the edge
    // unmarked, so ActOccurrence.PendingLedgerEdges offers it again on the host's next sealed-roster reopen
    // (SettleTrustLedgerEdgesHandler). Marked in the seal's own save, such an edge was lost for good. The residual
    // window is the reverse one: an append that landed and a mark that then failed re-offers the edge, and the ledger
    // has no idempotency key for it yet (occurrence + edge — a Practitioner decision, #8662).
    public static async Task ComposeAsync(
        IServiceProvider sp,
        TenantId? tenant,
        IReadOnlyList<TrustEdgeEligibilityRaised> raised,
        CancellationToken cancellationToken)
    {
        // Every edge the ledger took is marked, also when a later edge's append throws: what already landed is recorded
        // before the failure is rethrown, so it never becomes an edge that is offered (and appended) again. A mark that
        // fails while an append failure is already in flight does not replace it: the append failure is the one reported.
        var taken = new List<TrustEdgeEligibilityRaised>(raised.Count);
        ExceptionDispatchInfo? appendFailure = null;
        try
        {
            foreach (var eligibility in raised)
            {
                if (await AppendOneAsync(sp, eligibility.From, eligibility.To, eligibility.EdgeKind, cancellationToken).ConfigureAwait(false))
                    taken.Add(eligibility);
            }
        }
        catch (Exception ex)
        {
            appendFailure = ExceptionDispatchInfo.Capture(ex);
        }

        if (taken.Count > 0)
        {
            try
            {
                await sp.GetRequiredService<MarkLedgerEdgesComposedHandler>().HandleAsync(
                    new MarkLedgerEdgesComposedCommand(tenant, taken[0].OccurrenceId, taken), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception) when (appendFailure is not null)
            {
            }
        }

        appendFailure?.Throw();
    }

    // The ledger written is always the higher-order subject's (To — Teacher or Host, per the event's
    // own doc comment); From is carried on the entry only as provenance (Subjects), matching
    // AppendActEntryCommand's Actor/Signaller convention in GrantPorukaHandler.
    // True when the ledger took the edge (appended or sanction-withheld), false when it refused it for any other reason.
    private static async Task<bool> AppendOneAsync(
        IServiceProvider sp,
        AttendanceTrustSubjectRef from,
        AttendanceTrustSubjectRef to,
        AttendanceActRole edgeKind,
        CancellationToken cancellationToken)
    {
        var toActor = PlatformActorId.From(to.Opaque);
        var fromRef = PractitionerTrustSubjectRef.From(PlatformActorId.From(from.Opaque));
        var toRef = PractitionerTrustSubjectRef.From(toActor);
        var practitionerRole = edgeKind == AttendanceActRole.Teacher ? PractitionerActRole.Teacher : PractitionerActRole.Host;
        var practitionerEdgeKind = edgeKind == AttendanceActRole.Teacher ? TrustEdgeKind.Knowledge : TrustEdgeKind.Space;

        if (await sp.GetRequiredService<GetTrustLedgerHandler>().HandleAsync(new GetTrustLedgerQuery(toActor), cancellationToken).ConfigureAwait(false) is null)
        {
            try
            {
                await sp.GetRequiredService<OpenTrustLedgerHandler>().HandleAsync(new OpenTrustLedgerCommand(toActor), cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == "trust.ledger_already_exists")
            {
                // Check-then-open race: a concurrent seal/self-attest for the same actor opened it first
                // (OpenTrustLedgerHandler is not idempotent — it throws rather than no-op). Expected under
                // concurrency, not a refusal of THIS append — proceed to it below.
            }
        }

        try
        {
            await sp.GetRequiredService<AppendActEntryHandler>().HandleAsync(
                new AppendActEntryCommand(
                    toActor,
                    TrustActType.AttendanceConfirmed,
                    fromRef,
                    [fromRef, toRef],
                    new WeightConfigVersion(WeightVersion),
                    Role: practitionerRole,
                    EdgeKind: practitionerEdgeKind),
                cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex) when (ex.Message == "trust.weight_not_configured_for_act")
        {
            // Sanctioned withhold — see TrustReflectionClient.AppendToTrustLedgerAsync's own comment. Never retried.
            return true;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Any other domain refusal on this mirrored append must not crash the circuit — the seal
            // or self-attest that raised the eligibility already succeeded and is the source of truth. The edge
            // stays unmarked and is offered again on the next settlement.
            return false;
        }
    }
}
