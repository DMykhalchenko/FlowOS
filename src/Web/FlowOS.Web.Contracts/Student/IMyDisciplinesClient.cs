// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Student;

// «Дисципліни» of a student (D52-X102, #13938): what the page shows in one read, and the one write it has.
public interface IMyDisciplinesClient
{
    Task<MyDisciplinesDto> ReadAsync(PlatformActorId person, CancellationToken cancellationToken);

    // The whole choice, as it is after the tap.
    Task SaveAsync(PlatformActorId person, IReadOnlyList<string> chosen, CancellationToken cancellationToken);
}

public sealed record MyDisciplinesDto(IReadOnlyList<string> Chosen, IReadOnlyList<CatalogueGroup> Directions, IReadOnlyList<CatalogueEntry> Disciplines);
