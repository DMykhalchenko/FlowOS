// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// The people who are students of a space for the purpose of counting demand (DEC-270, Q2): its CRM clients with a linked account (DEC-032),
/// status <c>Active</c>, not erased. Ids only — no name, no e-mail — because the caller counts and never shows them (INV-PRIV-003). Declared in the
/// kernel so that <c>Relationships</c> counts interest in disciplines without reading CRM's table or holding its status ordinal; CRM answers for the
/// fact it owns.
/// </summary>
public interface ISpaceActiveLinkedStudents
{
    Task<IReadOnlyList<PlatformActorId>> ListAsync(TenantId space, CancellationToken cancellationToken);
}
