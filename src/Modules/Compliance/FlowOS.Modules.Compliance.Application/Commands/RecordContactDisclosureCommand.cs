// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Compliance.Application.Queries;
using FlowOS.Modules.Compliance.Domain.Aggregates;
using FlowOS.Modules.Compliance.Domain.ValueObjects;

namespace FlowOS.Modules.Compliance.Application.Commands;

public sealed record RecordContactDisclosureCommand(TenantId TenantId, PlatformActorId Viewer, DisclosedSubjectRef Subject);

public sealed class RecordContactDisclosureHandler
{
    private readonly IContactDisclosureRepository _disclosures;

    public RecordContactDisclosureHandler(IContactDisclosureRepository disclosures) => _disclosures = disclosures;

    public async Task HandleAsync(RecordContactDisclosureCommand command, CancellationToken cancellationToken)
    {
        var disclosure = ContactDisclosure.Record(command.TenantId, command.Viewer, command.Subject);
        await _disclosures.AddAsync(disclosure, cancellationToken).ConfigureAwait(false);
        await _disclosures.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
