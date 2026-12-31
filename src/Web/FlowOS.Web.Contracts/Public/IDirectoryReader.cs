// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Public;

/// <summary>What the catalogue of teachers and spaces reads (#13973). The web answers it inside the server, the app over the first-party API.</summary>
public interface IDirectoryReader
{
    /// <summary>What the filters offer. The person's own city only orders the cities; with no person named, the one who looks at the page.</summary>
    Task<DirectoryOptions> ReadOptionsAsync(PlatformActorId? person, CancellationToken cancellationToken);

    Task<DirectoryTeachers> ReadTeachersAsync(DirectoryTeachersRequest request, CancellationToken cancellationToken);

    Task<DirectorySpaces> ReadSpacesAsync(DirectorySpacesRequest request, CancellationToken cancellationToken);

    /// <summary>The totals of the switch; they answer for the city alone.</summary>
    Task<DirectoryTotals> ReadTotalsAsync(string? locality, CancellationToken cancellationToken);

    Task<CatalogSchedule> ReadScheduleAsync(DirectoryScheduleRequest request, CancellationToken cancellationToken);
}
