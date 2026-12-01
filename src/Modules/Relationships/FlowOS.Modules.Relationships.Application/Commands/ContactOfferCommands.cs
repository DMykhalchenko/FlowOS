// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// DEC-422 item 7 (D52-V4, D52-X7b): the ONE-TIME offer to a person who closed their contact to teachers (before the DEC-391 migration, when no choice was asked) — «show it to the teachers you train with?».

// Internal sweep — no public command, so it carries no actor.
public sealed record OfferContactOnceCommand(DateTimeOffset Now, int BatchSize = OfferContactOnceCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

// The sweep and the one-time backfill are the same job: it offers to every profile the aggregate says is eligible, and a profile once offered is never found again (its state is no longer null). The aggregate decides who is
// eligible; the repository only narrows what is read. A bounded batch per call, so a first run over many old profiles is worked off over several ticks.
public sealed class OfferContactOnceHandler
{
    private readonly IStudentProfileRepository _profiles;

    public OfferContactOnceHandler(IStudentProfileRepository profiles) => _profiles = profiles;

    // Returns how many profiles were offered this call. One save for the batch: the events reach the outbox in the same commit as the state.
    public async Task<int> HandleAsync(OfferContactOnceCommand command, CancellationToken cancellationToken)
    {
        var candidates = await _profiles.GetContactOfferCandidatesAsync(command.BatchSize, cancellationToken).ConfigureAwait(false);

        var offered = candidates.Count(profile => profile.OfferContactOnce(command.Now));
        if (offered > 0)
            await _profiles.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return offered;
    }
}

// Internal sweep: the offers nobody answered in thirty days lapse and count as declined (D52-X7c).
public sealed record ExpireContactOffersCommand(DateTimeOffset Now, int BatchSize = ExpireContactOffersCommand.DefaultBatchSize)
{
    public const int DefaultBatchSize = 200;
}

public sealed class ExpireContactOffersHandler
{
    private readonly IStudentProfileRepository _profiles;

    public ExpireContactOffersHandler(IStudentProfileRepository profiles) => _profiles = profiles;

    // Returns how many offers lapsed this call. One save for the batch: the events reach the outbox in the same commit as the state.
    public async Task<int> HandleAsync(ExpireContactOffersCommand command, CancellationToken cancellationToken)
    {
        var due = await _profiles.GetContactOffersDueAsync(command.Now, command.BatchSize, cancellationToken).ConfigureAwait(false);

        var expired = 0;
        foreach (var profile in due.Where(p => p.IsContactOfferDue(command.Now)))
        {
            profile.ExpireContactOffer(command.Now);
            expired++;
        }

        if (expired > 0)
            await _profiles.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return expired;
    }
}

public sealed record DeclineContactOfferCommand(PlatformActorId ActorId);

public sealed record AcceptContactOfferCommand(PlatformActorId ActorId, bool Phone, bool Email);

public sealed record GetContactOfferStateQuery(PlatformActorId ActorId);

public sealed class ContactOfferHandlers
{
    private readonly IStudentProfileRepository _profiles;
    private readonly TimeProvider _clock;

    public ContactOfferHandlers(IStudentProfileRepository profiles, TimeProvider? clock = null)
    {
        _profiles = profiles;
        _clock = clock ?? TimeProvider.System;
    }

    // null when the person has no profile or was never offered.
    public async Task<ContactOfferState?> GetStateAsync(GetContactOfferStateQuery query, CancellationToken cancellationToken)
        => (await _profiles.FindByActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false))?.ContactOffer;

    public async Task DeclineAsync(DeclineContactOfferCommand command, CancellationToken cancellationToken)
    {
        var profile = await _profiles.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("student.profile_not_found");

        profile.DeclineContactOffer(_clock.GetUtcNow());
        await _profiles.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // «Показати»: the chosen channels are turned on FOR TEACHERS ONLY; the spaces' switches are not touched.
    public async Task AcceptAsync(AcceptContactOfferCommand command, CancellationToken cancellationToken)
    {
        var profile = await _profiles.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("student.profile_not_found");

        profile.AcceptContactOffer(command.Phone, command.Email, _clock.GetUtcNow());
        await _profiles.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
