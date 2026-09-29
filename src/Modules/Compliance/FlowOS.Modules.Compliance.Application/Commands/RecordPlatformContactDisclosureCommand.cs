// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Compliance.Application.Queries;
using FlowOS.Modules.Compliance.Domain.Aggregates;

namespace FlowOS.Modules.Compliance.Application.Commands;

public sealed record RecordPlatformContactDisclosureCommand(PlatformActorId Viewer, PlatformActorId Student);

public sealed class RecordPlatformContactDisclosureHandler
{
    private readonly IPlatformContactDisclosureRepository _disclosures;

    public RecordPlatformContactDisclosureHandler(IPlatformContactDisclosureRepository disclosures)
        => _disclosures = disclosures;

    public async Task HandleAsync(RecordPlatformContactDisclosureCommand command, CancellationToken cancellationToken)
    {
        var disclosure = PlatformContactDisclosure.Record(command.Viewer, command.Student);
        await _disclosures.AddAsync(disclosure, cancellationToken).ConfigureAwait(false);
        await _disclosures.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
