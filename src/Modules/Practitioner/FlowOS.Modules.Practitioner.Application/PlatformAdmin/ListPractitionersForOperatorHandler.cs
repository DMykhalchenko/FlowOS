// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Practitioner.Application.PlatformAdmin;

public sealed record ListPractitionersForOperatorQuery(
    OperatorContext Operator, string? Term, int Skip = 0, int Take = ListPractitionersForOperatorQuery.DefaultPageSize)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 50;
}

/// <remarks>
/// Writes no audit entry itself, deliberately: the Practitioner module cannot reference the Platform module's
/// trail. The Web-layer client records the search (masked) BEFORE returning these rows, and a failed write
/// returns no data. The mandatory <see cref="OperatorContext"/> keeps the caller an operator surface.
/// </remarks>
public sealed class ListPractitionersForOperatorHandler
{
    private readonly IPlatformAdminPractitionerRepository _practitioners;

    public ListPractitionersForOperatorHandler(IPlatformAdminPractitionerRepository practitioners)
        => _practitioners = practitioners;

    public Task<PractitionerPage> HandleAsync(ListPractitionersForOperatorQuery query, CancellationToken cancellationToken)
    {
        var term = string.IsNullOrWhiteSpace(query.Term) ? null : query.Term.Trim();
        var take = Math.Clamp(query.Take, 1, ListPractitionersForOperatorQuery.MaxPageSize);
        return _practitioners.ListAsync(term, Math.Max(query.Skip, 0), take, cancellationToken);
    }
}
