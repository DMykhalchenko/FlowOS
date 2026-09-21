// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.Aggregates;

namespace FlowOS.Modules.Practitioner.Application.PlatformAdmin;

/// <summary>One practitioner as the operator directory shows it: a public identity and a status, nothing private.</summary>
public sealed record PractitionerListItem(
    Guid Id, string DisplayName, string Slug, PractitionerStatus Status, bool IsInternal);

/// <param name="TotalMatches">Every practitioner matching the term, across all pages.</param>
/// <param name="CountsByStatus">Across ALL practitioners, not the matches — the header line states the whole set.</param>
public sealed record PractitionerPage(
    IReadOnlyList<PractitionerListItem> Items,
    int TotalMatches,
    IReadOnlyDictionary<PractitionerStatus, int> CountsByStatus);

/// <summary>
/// The operator's read of every profile, including the platform's own service accounts that the public
/// listings exclude (#5423). A profile is platform-owned (DEC-011), so this spans no tenant and there is no
/// tenant filter to bypass; it lives under <c>Application/PlatformAdmin/</c> because it owes an operator
/// context and a read-audit entry (ADR-0022).
/// </summary>
public interface IPlatformAdminPractitionerRepository
{
    Task<PractitionerPage> ListAsync(string? term, int skip, int take, CancellationToken cancellationToken);
}
