// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

public sealed record RolesResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;

    public static RolesResult<T> Success(T value) => new(value, null);

    public static RolesResult<T> Fail(string error) => new(default, error);
}

public sealed record RoleHolderView(Guid AccountId, string Display, string Role, bool IsSelf);

/// <param name="ActorRole">The caller's own highest platform role, read from the store on THIS call — what the
/// page offers is what <see cref="IPlatformRolesAdminClient.GrantAsync"/> would accept.</param>
public sealed record RoleHoldersView(IReadOnlyList<RoleHolderView> Holders, string ActorRole);

/// <summary>
/// Who holds which platform role, and granting and revoking it (#5977, DEC-138 §3–§4). Platform-admin-only and
/// separate from any person-facing client: the only callers are surfaces behind <c>AuthorizationPolicies.PlatformAdmin</c>.
/// </summary>
public interface IPlatformRolesAdminClient
{
    Task<RolesResult<RoleHoldersView>> ListHoldersAsync(string operatorId, CancellationToken cancellationToken);

    /// <summary>Accounts answering to a phone, an email or an account key — the people a role could be granted to.</summary>
    Task<RolesResult<PersonLookupResult>> FindAccountsAsync(string term, string operatorId, CancellationToken cancellationToken);

    Task<RolesResult<bool>> GrantAsync(string operatorId, Guid accountId, string role, string reason, CancellationToken cancellationToken);

    Task<RolesResult<bool>> RevokeAsync(string operatorId, Guid accountId, string role, string reason, CancellationToken cancellationToken);
}
