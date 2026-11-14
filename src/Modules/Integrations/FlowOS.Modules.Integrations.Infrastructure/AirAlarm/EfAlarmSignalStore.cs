// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

public sealed class EfAlarmSignalStore(IntegrationsDbContext db) : IAlarmSignalStore
{
    public async Task<IReadOnlyDictionary<string, RegionAlarmState>> LoadAsync(string provider, CancellationToken cancellationToken) =>
        await db.RegionAlarmStates.Where(s => s.Provider == provider).ToDictionaryAsync(s => s.RegionId, StringComparer.Ordinal, cancellationToken).ConfigureAwait(false);

    public async Task<bool> SaveAsync(IReadOnlyCollection<RegionAlarmState> changed, IReadOnlyCollection<AlarmSignalInboxEntry> inbox, CancellationToken cancellationToken)
    {
        foreach (var state in changed)
        {
            if (db.Entry(state).State == EntityState.Detached)
                db.RegionAlarmStates.Add(state);
        }

        db.AlarmSignalInbox.AddRange(inbox);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another instance changed the same unit between the read and the write: its change stands, and the next poll compares again.
            return false;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The same signal was applied before — a retry, an overlapping poll, a second instance. Nothing of this batch was saved.
            return false;
        }
    }
}
