// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// #5544 — every transition carries the CALLER's own identities, for the same reason End does (#5505):
// the aggregate decides which party that makes them, and which of them this particular transition
// belongs to. Before this, the collaboration id was the whole credential on all five.
public sealed record AcceptCollaborationCommand(CollaborationId Id, CollaborationParty AcceptedBy);
public sealed record DeclineCollaborationCommand(CollaborationId Id, CollaborationParty DeclinedBy);
public sealed record WithdrawCollaborationCommand(CollaborationId Id, CollaborationParty WithdrawnBy);
public sealed record PauseCollaborationCommand(CollaborationId Id, CollaborationParty PausedBy);
public sealed record ResumeCollaborationCommand(CollaborationId Id, CollaborationParty ResumedBy);
// #5505 — EndedBy is the CALLER's own identities (actor id, administered tenant), not a claim about which
// party they are: StudioCollaboration.End resolves that against its own ids and refuses a non-party.
public sealed record EndCollaborationCommand(CollaborationId Id, string ReasonCode, CollaborationParty EndedBy);
public sealed record GrantPorukaCommand(CollaborationId Id, bool IsEmergingTalent, CollaborationParty GrantedBy);

public sealed class AcceptCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(AcceptCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Accept(command.AcceptedBy);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class DeclineCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(DeclineCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Decline(command.DeclinedBy);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class WithdrawCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(WithdrawCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Withdraw(command.WithdrawnBy);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class PauseCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(PauseCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Pause(command.PausedBy);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class ResumeCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(ResumeCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.Resume(command.ResumedBy);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

public sealed class EndCollaborationHandler(IStudioCollaborationRepository repository)
{
    public async Task<CollaborationDto> HandleAsync(EndCollaborationCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.End(command.ReasonCode, command.EndedBy);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return CollaborationDto.From(collaboration);
    }
}

// DEC-020 ("Порука... reflects on the endorsing studio's own platform Довіра via the act event
// model") — the accountability leg, found unwired by the #4369 reconciliation and filed as #4370.
// The ledger append happens HERE, inside the same handler a studio's own click invokes, rather than
// through an `IOutboxEventHandler` reacting to `PorukaGranted` asynchronously. Invariant 3
// (trust-ledger-blueprint.md §6, enforced by
// TrustLedgerGuardTests.AppendActEntry_HasOnlySanctionedParticipantInitiatedCallers) requires every
// `AppendActEntry` caller to be reachable from a participant's own action, never a background/
// scheduled/system one — an outbox consumer is exactly that background caller by construction
// (`DisciplineMastery`'s own comment: "A background principal may never append to the ledger,
// trust.system_actor_prohibited"). `StudioCollaboration` and `TrustLedger` are sibling aggregates in
// this SAME module sharing one `PractitionerDbContext`, so nothing crosses a module boundary and no
// event dispatch is needed to reach the ledger at all — this is same-module Application-layer
// composition, not the cross-module reaction the outbox exists for (AGENTS.md #1904).
public sealed class GrantPorukaHandler(
    IStudioCollaborationRepository repository,
    ITrustLedgerRepository ledgers,
    OpenTrustLedgerHandler openLedger,
    AppendActEntryHandler appendActEntry)
{
    // DEC-027 forward-only weighting — the config version `PorukaGranted` is priced under today, same
    // constant TrustReflectionClient/seeding use for the current live config.
    private const string WeightVersion = "neutral-v1";

    public async Task<CollaborationDto> HandleAsync(GrantPorukaCommand command, CancellationToken cancellationToken)
    {
        var collaboration = await repository.FindAsync(command.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("studio_collaboration.not_found");
        collaboration.GrantPoruka(command.IsEmergingTalent, command.GrantedBy);
        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await AppendStudioLedgerEntryAsync(collaboration, cancellationToken).ConfigureAwait(false);

        return CollaborationDto.From(collaboration);
    }

    // STUDIO AS A LEDGER ACTOR — the one real design call here. `TrustLedger` is keyed by
    // `PlatformActorId` only (blueprint §1: platform-scoped, no `TenantId`) and has no concept of a
    // tenant/studio actor anywhere in the module; there is no existing precedent either —
    // `StudioCollaborationActivated` ("Studio + Practitioner | mutual +Довіра", trust-economy.md line
    // 108) has never had a consumer. This follows the one shipped precedent for addressing a studio as
    // a discriminated subject elsewhere on the platform: `SubscriptionSubject.Studio(tenantId) =>
    // new(..., tenantId.Value)` (Platform module) uses the tenant's own Guid as the identity. If a
    // studio ever gains its own distinct platform-actor identity, every entry appended here must be
    // re-keyed together with it.
    //
    // `IsEmergingTalent` is deliberately not carried onto the entry — `TrustLedgerEntry`
    // (blueprint §3) has no field for it, and the altruism-multiplier framing it originally fed is
    // pre-community neutral per DEC-027 (M = 1.0 forced; #4369's reconciliation). It stays on
    // `PorukaGranted` for when multiplier activation ships.
    private async Task AppendStudioLedgerEntryAsync(StudioCollaboration collaboration, CancellationToken cancellationToken)
    {
        var studioActor = PlatformActorId.From(collaboration.TenantId.Value);

        if (await ledgers.FindByActorAsync(studioActor, cancellationToken).ConfigureAwait(false) is null)
            await openLedger.HandleAsync(new OpenTrustLedgerCommand(studioActor), cancellationToken).ConfigureAwait(false);

        var studioRef = TrustSubjectRef.From(studioActor);
        var practitionerRef = TrustSubjectRef.From(collaboration.PractitionerActorId);

        await appendActEntry.HandleAsync(
            new AppendActEntryCommand(
                studioActor,
                TrustActType.PorukaGranted,
                studioRef,
                [studioRef, practitionerRef],
                new WeightConfigVersion(WeightVersion)),
            cancellationToken).ConfigureAwait(false);
    }
}
