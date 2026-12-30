// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Platform;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Public;

// Everything `/practitioners` read for one address: see PrerenderHandoff.
public sealed record DirectorySnapshot(
    bool CatalogueExists,
    IReadOnlyList<string> Localities,
    string? ProfileCity,
    string? LoadedKey,
    IReadOnlyList<PractitionerSearchResultReadModel> Results,
    IReadOnlyDictionary<Guid, string> Avatars,
    bool HasMore,
    bool StudiosRead,
    string? StudiosKey,
    IReadOnlyList<StudioDirectoryListItemDto> Studios,
    bool StudiosHaveMore,
    string? TotalsKey,
    int? TeacherTotal,
    int? StudioTotal,
    string? ScheduleKey,
    CatalogSchedule Schedule);
