// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Tenants;

// #6957 / DEC-165 — the format and room link the studio's create form opens with. Same contract as
// SetPractitionerClassDefaultsCommand: replaces both values, blank clears, and the Pro gate (the studio's own
// subscription) runs first and only on a change INTO a gated value.
public sealed record SetTenantClassDefaultsCommand(TenantId TenantId, ClassFormat? Format, string? MeetingLink);

public sealed class SetTenantClassDefaultsHandler
{
    private readonly ITenantRepository _repository;
    private readonly IProEntitlementQuery _pro;

    public SetTenantClassDefaultsHandler(ITenantRepository repository, IProEntitlementQuery pro)
    {
        _repository = repository;
        _pro = pro;
    }

    public async Task HandleAsync(SetTenantClassDefaultsCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");

        var newLink = string.IsNullOrWhiteSpace(command.MeetingLink) ? null : command.MeetingLink.Trim();
        var intoGated = (command.Format is ClassFormat.Online or ClassFormat.Hybrid && tenant.DefaultClassFormat is not (ClassFormat.Online or ClassFormat.Hybrid))
            || (newLink is not null && newLink != tenant.DefaultMeetingLink);

        if (intoGated && !await _pro.IsProAsync(command.TenantId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);

        tenant.SetDefaultClassFormat(command.Format);
        tenant.SetDefaultMeetingLink(command.MeetingLink);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
