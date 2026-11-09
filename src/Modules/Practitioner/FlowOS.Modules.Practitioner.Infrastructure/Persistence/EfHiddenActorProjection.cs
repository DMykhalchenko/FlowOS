// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Domain.Hiding;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

// DEC-139 items 3, 7 and 8 for the Practitioner module: the local projection of hidden actors, the version rule, and «not ready» until the replay has marked it seeded.
internal sealed class EfHiddenActorProjection : IHiddenActorProjection, IPractitionerHiddenActors
{
    private readonly PractitionerDbContext _db;
    private readonly TimeProvider _clock;

    public EfHiddenActorProjection(PractitionerDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    // One atomic statement, not a load-modify-save: two events for the same actor delivered at once (the live drain and the start-up replay can overlap) cannot lose the higher version,
    // because the update only happens where the stored version is OLDER (ADR-0029: a constraint-style mechanism, not a row lock). A repeated or older event matches no row and changes nothing.
    public async Task ApplyAsync(PlatformActorId actorId, int level, long version, CancellationToken cancellationToken) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO practitioner.hidden_actors (actor_id, level, version)
            VALUES ({actorId.Value}, {level}, {version})
            ON CONFLICT (actor_id) DO UPDATE
                SET level = EXCLUDED.level, version = EXCLUDED.version
                WHERE practitioner.hidden_actors.version < EXCLUDED.version
            """,
            cancellationToken).ConfigureAwait(false);

    // Set once: a second mark keeps the first moment.
    public async Task MarkSeededAsync(CancellationToken cancellationToken) =>
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO practitioner.hiding_projection_state (id, seeded_at_utc)
            VALUES ({HidingProjectionState.SingleRowId}, {_clock.GetUtcNow()})
            ON CONFLICT (id) DO UPDATE
                SET seeded_at_utc = COALESCE(practitioner.hiding_projection_state.seeded_at_utc, EXCLUDED.seeded_at_utc)
            """,
            cancellationToken).ConfigureAwait(false);

    public Task<bool> IsSeededAsync(CancellationToken cancellationToken) =>
        _db.HidingProjectionStates.AnyAsync(s => s.SeededAtUtc != null, cancellationToken);

    public async Task<HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken)
    {
        if (!await IsSeededAsync(cancellationToken).ConfigureAwait(false))
            return HiddenActorSet.NotReady;

        var hidden = await _db.HiddenActors
            .AsNoTracking()
            .Where(h => h.Level >= minimumLevel)
            .Select(h => h.ActorId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new HiddenActorSet(true, hidden);
    }
}
