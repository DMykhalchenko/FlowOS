// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// «Шукаю», kind 2 (D52-X63c/X63d, #12156): who a space's request for a teacher reaches. A teacher has the discipline in their profile, and — for a request that is not online — a city
// the request's own city is among. The teacher's cities are the one their profile names and, for a teacher whose profile names none that the catalogue knows, the cities of the spaces
// they lead classes in (D52-X63d (2), until the profile asks for a catalogue city). An online request has no place, so it asks for no city. A request whose space has no catalogue city
// reaches nobody unless it is online: a place that cannot be named cannot be matched.
public static class TeacherSeekMatching
{
    public static bool Matches(
        string requestDiscipline, SessionFormat format, string? requestCity,
        IEnumerable<string> teacherDisciplines, IReadOnlyCollection<string> teacherCities)
    {
        if (!teacherDisciplines.Any(d => string.Equals(d, requestDiscipline, StringComparison.OrdinalIgnoreCase)))
            return false;

        return format == SessionFormat.Online
            || requestCity is not null && teacherCities.Contains(requestCity, StringComparer.OrdinalIgnoreCase);
    }
}
