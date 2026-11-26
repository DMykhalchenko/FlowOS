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

// Roles and the audit trail share PlatformDbContext, and within ONE child scope both go through the same
// instance: the entry is staged, then the role write's own save commits it — a change never lacks its entry and
// an entry never records a change that did not happen. The scope is fresh per call (#2453, ADR-0014).
//
// Every rule is re-checked here against the STORE, not against the caller's cookie or circuit claims: a
// revoked operator's open circuit still carries the role it had when it connected, and this is the door that
// must not honour it.
public sealed class PlatformRolesAdminClient : IPlatformRolesAdminClient
{
    public const string ErrorNoOperator = "roles.no_operator";
    public const string ErrorNotAuthorized = "roles.not_authorized";
    public const string ErrorAuditFailed = "roles.audit_failed";
    public const string ErrorReadFailed = "roles.read_failed";
    public const string ErrorWriteFailed = "roles.write_failed";
    public const string ErrorReasonRequired = "roles.reason_required";
    public const string ErrorUnknownRole = "roles.unknown_role";
    public const string ErrorNoSuchAccount = "roles.no_such_account";
    public const string ErrorAlreadyHolds = "roles.already_holds_a_role";
    public const string ErrorDoesNotHold = "roles.does_not_hold_role";
    public const string ErrorLastOwner = "roles.last_owner";
    public const string ErrorSelfGrant = "roles.self_grant";

    public const int LookupCap = 5;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PlatformRolesAdminClient> _logger;

    public PlatformRolesAdminClient(IServiceScopeFactory scopeFactory, ILogger<PlatformRolesAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<RolesResult<RoleHoldersView>> ListHoldersAsync(string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actorId))
            return RolesResult<RoleHoldersView>.Fail(ErrorNoOperator);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var actorRole = await ActorRoleAsync(users, actorId).ConfigureAwait(false);
            if (actorRole is null || !PlatformRoleHierarchy.AtOrAbove(FlowOSRoles.PlatformAdmin).Contains(actorRole))
                return RolesResult<RoleHoldersView>.Fail(ErrorNotAuthorized);

            var context = ContextFor(actorId);
            try
            {
                await scope.ServiceProvider.GetRequiredService<OperatorAuditTrail>()
                    .RecordOpenAsync(context, OperatorAuditActions.RolesOpen, OperatorAuditSubjectKind.Role, actorId, null, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "The operator audit entry for the platform roles list could not be written");
                return RolesResult<RoleHoldersView>.Fail(ErrorAuditFailed);
            }

            var byAccount = new Dictionary<Guid, (FlowOSUser User, List<string> Roles)>();
            foreach (var role in PlatformRoleHierarchy.Grantable)
            {
                foreach (var holder in await users.GetUsersInRoleAsync(role).ConfigureAwait(false))
                {
                    if (!byAccount.TryGetValue(holder.Id, out var entry))
                        byAccount[holder.Id] = entry = (holder, []);
                    entry.Roles.Add(role);
                }
            }

            // One row per role held, not per person: a person still holding two roles from before the model
            // was graded must be able to see and revoke each one.
            var holders = byAccount.Values
                .SelectMany(e => e.Roles.Select(role => new RoleHolderView(e.User.Id, DisplayOf(e.User), role, e.User.Id == actorId)))
                .OrderByDescending(h => PlatformRoleHierarchy.Rank(h.Role))
                .ThenBy(h => h.Display, StringComparer.OrdinalIgnoreCase)
                .ThenBy(h => h.AccountId).ThenBy(h => h.Role, StringComparer.Ordinal) // #11449 — two people of one display name, one person's two roles
                .ToList();

            return RolesResult<RoleHoldersView>.Success(new RoleHoldersView(holders, actorRole));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading the platform role holders failed");
            return RolesResult<RoleHoldersView>.Fail(ErrorReadFailed);
        }
    }

    public async Task<RolesResult<PersonLookupResult>> FindAccountsAsync(
        string term, string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actorId))
            return RolesResult<PersonLookupResult>.Fail(ErrorNoOperator);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var actorRole = await ActorRoleAsync(users, actorId).ConfigureAwait(false);
            if (actorRole is null || !PlatformRoleHierarchy.AtOrAbove(FlowOSRoles.PlatformAdmin).Contains(actorRole))
                return RolesResult<PersonLookupResult>.Fail(ErrorNotAuthorized);

            try
            {
                await scope.ServiceProvider.GetRequiredService<OperatorAuditTrail>()
                    .RecordSearchAsync(ContextFor(actorId), OperatorAuditActions.UsersLookup, term, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "The operator audit entry for a platform role account lookup could not be written");
                return RolesResult<PersonLookupResult>.Fail(ErrorAuditFailed);
            }

            var found = await scope.ServiceProvider.GetRequiredService<IPersonAccountReader>()
                .FindAsync(term, LookupCap, cancellationToken).ConfigureAwait(false);
            return RolesResult<PersonLookupResult>.Success(found);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform role account lookup failed");
            return RolesResult<PersonLookupResult>.Fail(ErrorReadFailed);
        }
    }

    public Task<RolesResult<bool>> GrantAsync(
        string operatorId, Guid accountId, string role, string reason, CancellationToken cancellationToken)
        => ChangeAsync(operatorId, accountId, role, reason, grant: true, cancellationToken);

    public Task<RolesResult<bool>> RevokeAsync(
        string operatorId, Guid accountId, string role, string reason, CancellationToken cancellationToken)
        => ChangeAsync(operatorId, accountId, role, reason, grant: false, cancellationToken);

    private async Task<RolesResult<bool>> ChangeAsync(
        string operatorId, Guid accountId, string role, string reason, bool grant, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actorId))
            return RolesResult<bool>.Fail(ErrorNoOperator);
        if (string.IsNullOrWhiteSpace(reason))
            return RolesResult<bool>.Fail(ErrorReasonRequired);
        if (!PlatformRoleHierarchy.IsGrantable(role))
            return RolesResult<bool>.Fail(ErrorUnknownRole);
        // DEC-319 (#7580): nobody gives a role, or the right «Юрист», to himself — proven here, in the one door that grants, not on the page.
        if (grant && actorId == accountId)
            return RolesResult<bool>.Fail(ErrorSelfGrant);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var users = sp.GetRequiredService<UserManager<FlowOSUser>>();

            var actorRole = await ActorRoleAsync(users, actorId).ConfigureAwait(false);
            if (actorRole is null || !PlatformRoleHierarchy.MayManage(actorRole, role))
                return RolesResult<bool>.Fail(ErrorNotAuthorized);

            var target = await users.FindByIdAsync(accountId.ToString()).ConfigureAwait(false);
            if (target is null)
                return RolesResult<bool>.Fail(ErrorNoSuchAccount);

            var held = await users.GetRolesAsync(target).ConfigureAwait(false);
            if (grant)
            {
                // DEC-138 §1: a person holds exactly one role. Changing someone's role is a revoke and a grant,
                // each audited with its own reason, rather than a third verb the audit trail has no key for.
                // The right «Юрист» is beside a grade, so only a grade is held «exactly one»; the right is held or it is not.
                if (role == FlowOSRoles.PlatformLegal ? held.Contains(role) : held.Any(PlatformRoleHierarchy.IsRanked))
                    return RolesResult<bool>.Fail(ErrorAlreadyHolds);
            }
            else
            {
                if (!held.Contains(role))
                    return RolesResult<bool>.Fail(ErrorDoesNotHold);

                if (role == FlowOSRoles.PlatformOwner
                    && (await users.GetUsersInRoleAsync(FlowOSRoles.PlatformOwner).ConfigureAwait(false)).Count <= 1)
                    return RolesResult<bool>.Fail(ErrorLastOwner);
            }

            if (grant)
                await EnsureRoleExistsAsync(sp.GetRequiredService<RoleManager<FlowOSRole>>(), role).ConfigureAwait(false);

            // The audit trail has no field for the role itself, only the action and a free reason — so the role
            // leads the reason, and the entry reads the same to the audit page as it does here.
            sp.GetRequiredService<OperatorAuditTrail>().StageChange(
                ContextFor(actorId),
                grant ? OperatorAuditActions.RolesGrant : OperatorAuditActions.RolesRevoke,
                OperatorAuditSubjectKind.Role,
                target.Id,
                subjectStudioId: null,
                $"{role}: {reason.Trim()}");

            var result = grant
                ? await users.AddToRoleAsync(target, role).ConfigureAwait(false)
                : await users.RemoveFromRoleAsync(target, role).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                _logger.LogError(
                    "Platform role {Action} of {Role} on {Account} failed: {Errors}",
                    grant ? "grant" : "revoke", role, target.Id, string.Join("; ", result.Errors.Select(e => e.Description)));
                return RolesResult<bool>.Fail(ErrorWriteFailed);
            }

            // A revoked operator's cookie must stop working on the next request, not when its validation
            // interval lapses; the stamp is what the cookie validator compares.
            await users.UpdateSecurityStampAsync(target).ConfigureAwait(false);
            return RolesResult<bool>.Success(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform role change failed");
            return RolesResult<bool>.Fail(ErrorWriteFailed);
        }
    }

    private static async Task<string?> ActorRoleAsync(UserManager<FlowOSUser> users, Guid actorId)
    {
        var actor = await users.FindByIdAsync(actorId.ToString()).ConfigureAwait(false);
        return actor is null ? null : PlatformRoleHierarchy.Highest(await users.GetRolesAsync(actor).ConfigureAwait(false));
    }

    private static async Task EnsureRoleExistsAsync(RoleManager<FlowOSRole> roles, string role)
    {
        if (!await roles.RoleExistsAsync(role).ConfigureAwait(false))
            await roles.CreateAsync(new FlowOSRole(role)).ConfigureAwait(false);
    }

    private static OperatorContext ContextFor(Guid actorId)
        => new(PlatformActorId.From(actorId), System.Diagnostics.Activity.Current?.TraceId.ToString());

    // Email in full, a phone masked to its last four digits — the same floor as /platform/users.
    private static string DisplayOf(FlowOSUser user)
        => !string.IsNullOrWhiteSpace(user.Email)
            ? user.Email
            : !string.IsNullOrWhiteSpace(user.PhoneNumber)
                ? PhoneMask.Phone(user.PhoneNumber)
                : user.Id.ToString("N")[..8];
}
