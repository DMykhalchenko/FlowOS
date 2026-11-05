// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

// DEC-270 (#7464). Raw SQL, because the join crosses two schemas (relationships.* and crm.clients) that two DbContexts own — there is no
// module reference to make, and the count must be taken by the database (Q3). The CRM columns read are linked_actor_id, tenant_id, status
// and is_erased of crm.clients, as CrmDbContext maps them.
public sealed class EfSpaceDemandReader : ISpaceDemandReader
{
    // crm.clients.status is stored as the ClientStatus ordinal and Active = 0 (CRM's enum is append-only); this module cannot reference the enum.
    private const int ClientStatusActive = 0;

    private readonly RelationshipsDbContext _db;

    public EfSpaceDemandReader(RelationshipsDbContext db) => _db = db;

    public async Task<IReadOnlyList<SessionRequestDemandRow>> GetSessionRequestGroupsAsync(
        TenantId space, string timeZoneId, CancellationToken cancellationToken)
    {
        var spaceId = space.Value;
        var rows = await _db.Database
            .SqlQuery<SessionRequestGroup>(
                $"""
                SELECT EXTRACT(ISODOW FROM (r.window_starts_at AT TIME ZONE {timeZoneId}))::int AS "IsoDay",
                       EXTRACT(HOUR FROM (r.window_starts_at AT TIME ZONE {timeZoneId}))::int AS "Hour",
                       r.format AS "Format",
                       COUNT(DISTINCT r.student_actor_id)::int AS "People"
                FROM relationships.session_interest_requests AS r
                WHERE r.status = {nameof(RequestStatus.Open)} AND r.studio_hint_id = {spaceId}
                GROUP BY 1, 2, 3
                HAVING COUNT(DISTINCT r.student_actor_id) >= {AggregateDisclosure.MinimumGroupSize}
                ORDER BY "People" DESC, "IsoDay", "Hour"
                """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(r => new SessionRequestDemandRow(
            r.IsoDay == 7 ? DayOfWeek.Sunday : (DayOfWeek)r.IsoDay,
            r.Hour,
            Enum.Parse<SessionFormat>(r.Format),
            r.People))];
    }

    public async Task<IReadOnlyList<DisciplineInterestRow>> GetDisciplineInterestGroupsAsync(
        TenantId space, CancellationToken cancellationToken)
    {
        var spaceId = space.Value;
        var rows = await _db.Database
            .SqlQuery<DisciplineGroup>(
                $"""
                SELECT d.discipline AS "Discipline", COUNT(DISTINCT p.actor_id)::int AS "People"
                FROM relationships.student_profiles AS p
                JOIN crm.clients AS c
                  ON c.linked_actor_id = p.actor_id
                 AND c.tenant_id = {spaceId}
                 AND c.status = {ClientStatusActive}
                 AND c.is_erased = FALSE
                CROSS JOIN LATERAL jsonb_array_elements_text(p.discipline_preferences) AS d(discipline)
                GROUP BY d.discipline
                HAVING COUNT(DISTINCT p.actor_id) >= {AggregateDisclosure.MinimumGroupSize}
                ORDER BY "People" DESC, "Discipline"
                """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(r => new DisciplineInterestRow(r.Discipline, r.People))];
    }

    private sealed class SessionRequestGroup
    {
        public int IsoDay { get; set; }
        public int Hour { get; set; }
        public string Format { get; set; } = null!;
        public int People { get; set; }
    }

    private sealed class DisciplineGroup
    {
        public string Discipline { get; set; } = null!;
        public int People { get; set; }
    }
}
