// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Commands;

// #6213 — the checkbox-OFF counterpart to ResolveOrCreateLinkedClientCommand: an unauthenticated booking
// visitor who declines registration has no PlatformActorId to resolve by, so the only dedup key available
// is the phone number that #6214's OTP step just verified. Resolution strategy, deliberately the "never
// guess" shape TelegramContactSharedHandler already established for the exact same primitive
// (FindByPhoneAsync, #4513/#5119):
//   1. Find non-erased Clients by (tenant, phone) — a returning visitor resubmitting the form (retry, page
//      refresh) must land on the SAME Client, or Booking's per-ClientId duplicate-active-booking guard
//      would never see their prior attempt and silently stop protecting them.
//   2. Exactly one match -> return its Id unchanged. Not re-profiled from the new submission: an unlinked
//      Client is not "owned" the way Link() implies consent to, so a resubmission with a changed name must
//      not silently overwrite what a studio may already have edited.
//   3. Zero OR several matches -> create a new, unlinked Client via Client.Create. Several matches is
//      ambiguous by construction (phone carries no uniqueness constraint, unlike email/uq_clients_tenant_email)
//      and this command must never guess which existing record is "the same person" — creating a fresh
//      record a studio can merge by hand is the same non-guess TelegramContactSharedHandler makes when it
//      declines to bind on an ambiguous match, applied here to creation instead of linking.
public sealed record ResolveOrCreateUnlinkedClientCommand(
    TenantId TenantId,
    string FirstName,
    string LastName,
    string Phone,
    string? Email = null,
    bool GdprConsentGiven = false);

public sealed class ResolveOrCreateUnlinkedClientHandler
{
    private readonly IClientRepository _repository;

    public ResolveOrCreateUnlinkedClientHandler(IClientRepository repository) => _repository = repository;

    public async Task<ClientId> HandleAsync(ResolveOrCreateUnlinkedClientCommand command, CancellationToken cancellationToken)
    {
        var matches = await _repository
            .FindByPhoneAsync(command.TenantId, command.Phone, cancellationToken)
            .ConfigureAwait(false);

        if (matches.Count == 1)
        {
            return matches[0].Id;
        }

        var created = Client.Create(command.TenantId, command.FirstName, command.LastName, command.Email, command.Phone, command.GdprConsentGiven, lastNameOptional: true, origin: ClientOrigin.Guest);
        await _repository.AddAsync(created, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return created.Id;
    }
}
