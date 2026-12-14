// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// D52-X91 — the classes of a space as «Попит» reads them to tell who leads a discipline: future ones and those of the last eight weeks. The caller has already passed
// the demand page's own gate (space_demand_forbidden); this client adds none. A class's leader is its roster instructor, or for a visiting practitioner's slot its owner.
public interface ISpaceLeadClient
{
    Task<IReadOnlyList<DemandLeadClass>> GetClassesAsync(TenantId space, CancellationToken cancellationToken);
}

// ADR-0014: every read resolves its services from a fresh child scope.
public sealed class SpaceLeadClient : ISpaceLeadClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    public SpaceLeadClient(IServiceScopeFactory scopeFactory, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
    }

    public async Task<IReadOnlyList<DemandLeadClass>> GetClassesAsync(TenantId space, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var rows = await services.GetRequiredService<ISpaceLedClassReader>()
            .GetSinceAsync(space, _clock.GetUtcNow() - DemandLeadRule.PastPeriod, cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
            return [];

        var roster = (await services.GetRequiredService<IStudioInstructorRepository>().GetByTenantAsync(space, cancellationToken).ConfigureAwait(false))
            .ToDictionary(i => i.Id.Value, i => i.DisplayName);

        var owners = rows.Where(r => r.InstructorId is null && r.OwnerKind == SlotOwnerKind.Practitioner).Select(r => r.OwnerId).Distinct().ToList();
        var ownerNames = owners.Count == 0
            ? new Dictionary<Guid, string>()
            : (await services.GetRequiredService<IPractitionerProfileRepository>()
                .GetByActorIdsAsync([.. owners.Select(o => new PlatformActorId(o))], cancellationToken).ConfigureAwait(false))
                .ToDictionary(p => p.ActorId.Value, p => p.DisplayName);

        return [.. rows.Select(r => r.InstructorId is { } instructor
            ? new DemandLeadClass(r.Discipline, r.StartUtc, instructor.Value, roster.GetValueOrDefault(instructor.Value, string.Empty))
            : new DemandLeadClass(r.Discipline, r.StartUtc, r.OwnerId, ownerNames.GetValueOrDefault(r.OwnerId, string.Empty)))];
    }
}
