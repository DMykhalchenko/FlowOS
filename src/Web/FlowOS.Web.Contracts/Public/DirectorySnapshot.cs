// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Public;

// Everything `/practitioners` read for one address: see PrerenderHandoff.
public sealed record DirectorySnapshot(
    DirectoryOptions Options,
    string? TeachersKey,
    DirectoryTeachers Teachers,
    bool SpacesRead,
    string? SpacesKey,
    DirectorySpaces Spaces,
    string? TotalsKey,
    DirectoryTotals? Totals,
    string? ScheduleKey,
    CatalogSchedule Schedule);
