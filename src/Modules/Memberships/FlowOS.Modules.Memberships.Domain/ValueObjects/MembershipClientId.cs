// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

/// <summary>Cross-module value — mirrors the client identity without referencing CRM internals.</summary>
public readonly record struct MembershipClientId(Guid Value)
{
    public static MembershipClientId New() => new(Guid.NewGuid());
}
