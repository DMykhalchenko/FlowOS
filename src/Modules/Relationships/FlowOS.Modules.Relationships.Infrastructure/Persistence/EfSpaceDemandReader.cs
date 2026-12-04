// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

// DEC-270 (#7464). Raw SQL over Relationships' OWN tables only, because RequestedWindow is a converted value and the count must be taken by the
// database. Who the space's students are comes from CRM through ISpaceActiveLinkedStudents (a kernel contract) — never from CRM's table.
public sealed class EfSpaceDemandReader : ISpaceDemandReader
{
    private readonly RelationshipsDbContext _db;
    private readonly ISpaceActiveLinkedStudents _students;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public EfSpaceDemandReader(RelationshipsDbContext db, ISpaceActiveLinkedStudents students, IDisciplineTaxonomyReader taxonomy)
    {
        _db = db;
        _students = students;
        _taxonomy = taxonomy;
    }

    // Requests with a date only: a «Шукаю» request carries «Коли», and «Попит» groups those from layer 5 on (#12147).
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
                  AND r.window_starts_at IS NOT NULL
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
        var students = (await _students.ListAsync(space, cancellationToken).ConfigureAwait(false)).Select(s => s.Value).ToArray();
        if (students.Length == 0)
            return [];

        // D49-D12 / INV-PRIV-003: a confidential discipline is not counted at all, however many students declared it (until #7672).
        var confidential = _taxonomy.GetAll().Where(e => e.Confidential).Select(e => e.Name.ToLowerInvariant()).ToArray();

        var rows = await _db.Database
            .SqlQuery<DisciplineGroup>(
                $"""
                SELECT d.discipline AS "Discipline", COUNT(DISTINCT p.actor_id)::int AS "People"
                FROM relationships.student_profiles AS p
                CROSS JOIN LATERAL jsonb_array_elements_text(p.discipline_preferences) AS d(discipline)
                WHERE p.actor_id = ANY({students})
                  AND NOT (lower(d.discipline) = ANY({confidential}))
                  AND d.discipline NOT LIKE 'audience.%'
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
