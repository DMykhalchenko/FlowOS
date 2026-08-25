// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfPractitionerIntegrationRepository : IPractitionerIntegrationRepository
{
    private readonly PractitionerDbContext _db;

    public EfPractitionerIntegrationRepository(PractitionerDbContext db) => _db = db;

    public Task<PractitionerIntegration?> FindAsync(
        PlatformActorId actorId, PractitionerIntegrationProvider provider, CancellationToken cancellationToken)
        => _db.PractitionerIntegrations
            .FirstOrDefaultAsync(i => i.ActorId == actorId && i.Provider == provider, cancellationToken);

    public Task<PractitionerIntegration?> FindByIdAsync(PractitionerIntegrationId id, CancellationToken cancellationToken)
        => _db.PractitionerIntegrations.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PractitionerIntegration>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.PractitionerIntegrations
            .Where(i => i.ActorId == actorId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<PractitionerIntegration>> GetAllConnectedAsync(
        PractitionerIntegrationProvider provider, CancellationToken cancellationToken)
        => await _db.PractitionerIntegrations
            .Where(i => i.Provider == provider && i.Status == PractitionerIntegrationStatus.Connected)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(PractitionerIntegration integration, CancellationToken cancellationToken)
    {
        _db.PractitionerIntegrations.Add(integration);
        return Task.CompletedTask;
    }

    public async Task DeleteCalendarDataAsync(PractitionerIntegrationId practitionerIntegrationId, CancellationToken cancellationToken)
    {
        await _db.PractitionerCalendarSyncRecords
            .Where(r => r.PractitionerIntegrationId == practitionerIntegrationId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await _db.PractitionerCalendarBusyBlocks
            .Where(b => b.PractitionerIntegrationId == practitionerIntegrationId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
