// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// #7553 / D34-O2 — how many accounts were registered in the window and how many of them hold no phone, for the
/// platform home's «Тиждень у числах». Sums only: no row of the result names or identifies a person.
/// </summary>
public sealed record GetNewAccountCountsQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc);

/// <param name="Total">Accounts whose registration time falls in the window.</param>
/// <param name="WithoutPhone">Of those, the ones that hold no phone number.</param>
/// <param name="CountedSince">The earliest registration time any account carries — null while none does. Accounts that
/// existed before the column have no registration time and are in no window, so a window that opens before this
/// instant is a lower bound, not a total (<see cref="NewAccountCounts.IsComplete"/>).</param>
public sealed record NewAccountCounts(int Total, int WithoutPhone, DateTimeOffset? CountedSince)
{
    /// <summary>False when the window opens before the first stamped registration: older accounts are not counted
    /// anywhere, so the figure must be shown as unknown, never as a count (unknown is not zero).</summary>
    public bool IsComplete(DateTimeOffset windowFromUtc) => CountedSince is { } since && since <= windowFromUtc;
}

public sealed class GetNewAccountCountsHandler
{
    private readonly IPlatformAdminAccountsRepository _accounts;

    public GetNewAccountCountsHandler(IPlatformAdminAccountsRepository accounts) => _accounts = accounts;

    public Task<NewAccountCounts> HandleAsync(GetNewAccountCountsQuery query, CancellationToken cancellationToken) =>
        _accounts.CountRegisteredAsync(query.FromUtc, query.ToUtc, cancellationToken);
}

public interface IPlatformAdminAccountsRepository
{
    Task<NewAccountCounts> CountRegisteredAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
}
