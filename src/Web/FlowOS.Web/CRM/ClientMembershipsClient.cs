// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.CRM;

public interface IClientMembershipsClient
{
    // #8286 — per client of this studio: the membership they would draw on today. A client with none is ABSENT from the result.
    Task<IReadOnlyDictionary<Guid, ClientMembershipSummary>> GetSummariesAsync(
        TenantId tenantId, IReadOnlyCollection<ClientDto> clients, CancellationToken cancellationToken);
}

// SCOPE-ISOLATED (ADR-0014), like ClientVisitsClient: the «Учні» cell loads beside other cells on the circuit's DbContext.
// The query is the «Люди» row's own (#7058): valid on the studio's today, soonest expiry first — so this list and the booking
// path never name different memberships for the same person.
public sealed class ClientMembershipsClient : IClientMembershipsClient
{
    // «Абонемент закінчується» (D27-S7): the membership runs out within this many days of the studio's today (owner, 2026-10-26).
    public const int EndingWithinDays = 14;

    private readonly IServiceScopeFactory _scopeFactory;

    public ClientMembershipsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyDictionary<Guid, ClientMembershipSummary>> GetSummariesAsync(
        TenantId tenantId, IReadOnlyCollection<ClientDto> clients, CancellationToken cancellationToken)
    {
        if (clients.Count == 0)
            return new Dictionary<Guid, ClientMembershipSummary>();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var today = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);

        var usable = await sp.GetRequiredService<GetUsableMembershipsForClientsQueryHandler>()
            .HandleAsync(new GetUsableMembershipsForClientsQuery(tenantId, [.. clients.Select(c => new MembershipClientId(c.Id))], today), cancellationToken)
            .ConfigureAwait(false);

        return usable.ToDictionary(
            kv => kv.Key,
            kv =>
            {
                // A validity bound is a day LABEL (#3066), compared as the aggregate does — by its date, not shifted into the studio's zone.
                var until = DateOnly.FromDateTime(kv.Value.ValidUntil.UtcDateTime);
                return new ClientMembershipSummary(kv.Value.PlanName, until, until <= today.AddDays(EndingWithinDays),
                    kv.Value.IsUnlimited ? null : kv.Value.RemainingVisits);
            });
    }
}
