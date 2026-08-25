// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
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

    public static async Task AppendAsync(
        IServiceProvider sp,
        IReadOnlyList<TrustEdgeEligibilityRaised> raised,
        CancellationToken cancellationToken)
    {
        foreach (var eligibility in raised)
        {
            await AppendOneAsync(sp, eligibility.From, eligibility.To, eligibility.EdgeKind, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // The ledger written is always the higher-order subject's (To — Teacher or Host, per the event's
    // own doc comment); From is carried on the entry only as provenance (Subjects), matching
    // AppendActEntryCommand's Actor/Signaller convention in GrantPorukaHandler.
    private static async Task AppendOneAsync(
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
        }
        catch (InvalidOperationException ex) when (ex.Message == "trust.weight_not_configured_for_act")
        {
            // Sanctioned withhold — see TrustReflectionClient.AppendToTrustLedgerAsync's own comment.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Any other domain refusal on this mirrored append must not crash the circuit — the seal
            // or self-attest that raised the eligibility already succeeded and is the source of truth.
        }
    }
}
