// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Domain.ValueObjects;

public readonly record struct ClientInvitationId(Guid Value)
{
    public static ClientInvitationId New() => new(Guid.NewGuid());
}
