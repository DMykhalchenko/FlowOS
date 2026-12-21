// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>
/// What the product can say about whether an account holds data. <see cref="Unknown"/> is not a soft
/// «Empty»: «Empty» is asserted only when every registered probe answered zero and a control passed
/// (spec → *The emptiness indicator*), computed by <see cref="IEmptinessCalculator"/>. Coverage is
/// partial as of this slice — <c>EmptinessProbeRegistryCoverageTests</c> (tests/Architecture) names
/// which person-carrying entities are probed and which are excluded, each with a reason — so «Порожній»
/// stays honest for what IS probed while the excluded sources are filled in by follow-up work.
/// </summary>
public enum EmptinessState
{
    Empty,
    HasData,
    Unknown,
}

public sealed record UserAccountView(
    PersonAccount Account,
    int ActiveTelegramBindings,
    DateTimeOffset? TelegramBoundAtUtc,
    EmptinessState Emptiness,
    bool IsLastUsablePlatformOwner = false,
    // #7008 — a platform-privileged role or the Host tenant-owner facet (DEC-137 §5's conflict set), as a
    // per-account HINT carried only on duplicate-phone rows: it tells the page whether a merge would be
    // role-conflict-refused (so the merge key disables with its reason) and whether a release (action C)
    // is the available repair. Default false, and false wherever it was not computed; the handler re-proves
    // it on the account it acts on, so a wrong hint can only mis-enable a key that then refuses, never act.
    bool HoldsPrivilegedRole = false);

public sealed record UserLookupView(
    PlatformAdminLookupKind Kind,
    IReadOnlyList<UserAccountView> Accounts,
    int TotalMatches)
{
    public bool Truncated => TotalMatches > Accounts.Count;
}

/// <summary>A duplicated value (a masked number or a masked Telegram id) and the accounts that hold it.</summary>
public sealed record UserDuplicateGroup(string Value, IReadOnlyList<UserAccountView> Accounts);

public sealed record UserDuplicatesView(
    IReadOnlyList<UserDuplicateGroup> Phones,
    IReadOnlyList<UserDuplicateGroup> Telegram,
    DateTimeOffset ComputedAtUtc)
{
    public int Total => Phones.Count + Telegram.Count;
}

public sealed record UsersResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;

    public static UsersResult<T> Success(T value) => new(value, null);

    public static UsersResult<T> Fail(string error) => new(default, error);
}

/// <summary>
/// The platform operator's person lookup (#5879) — deliberately separate from any person-facing client,
/// like <c>IPrivacyRequestAdminClient</c>: every read here names other people, so the only callers are
/// surfaces behind <c>AuthorizationPolicies.PlatformAdmin</c>. Read-only: nothing here changes an account.
/// </summary>
public interface IUsersAdminClient
{
    Task<UsersResult<UserLookupView>> FindAsync(string term, string operatorId, CancellationToken cancellationToken);

    Task<UsersResult<UserDuplicatesView>> GetDuplicatesAsync(string operatorId, CancellationToken cancellationToken);

    // #5976 / DEC-141 — the account controls. Each answers with the change ALREADY committed plus what became
    // of the message to the person, or with a typed refusal key (`identity_control.*`, `user.*`) the page
    // words; nothing here throws for a domain refusal, because a refusal is an answer the sheet shows.
    Task<UsersResult<AccountControlResult>> LockAsync(
        OperatorContext @operator, Guid accountId, AccountLockKind? kind, string reason, CancellationToken cancellationToken);

    Task<UsersResult<AccountControlResult>> UnlockAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken);

    Task<UsersResult<AccountControlResult>> RevokeAllSessionsAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken);

    Task<UsersResult<AccountControlResult>> MarkInternalAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken);

    Task<UsersResult<AccountControlResult>> ClearInternalAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken);

    // #5975, action B — independent of the merge (A): revokes one door, never an account. No person-facing
    // notification (unlike lock/unlock), so the result carries none — AccountNotificationOutcome.NotApplicable,
    // the same shape RevokeAllSessionsAsync/MarkInternalAsync/ClearInternalAsync already use.
    Task<UsersResult<AccountControlResult>> RevokeTelegramBindingAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken);

    // #5975, action A / DEC-137. The caller passes the two accounts a duplicate-phone group names — never
    // which one is the survivor; that is DEC-116 (ruling 3 is DEC-117's)'s rule (the phone-keyed account), re-derived here from the
    // live report, not from what the page happened to render.
    Task<UsersResult<MergeAccountsOutcomeView>> MergeAsync(
        OperatorContext @operator, Guid accountIdA, Guid accountIdB, string reason, CancellationToken cancellationToken);

    // #7008, action C / DEC-137 §9 — the release-without-survivor case a merge cannot run (the other account
    // holds the Host role, this empty phone-keyed duplicate gives up the number instead). The caller names the
    // phone-keyed duplicate; emptiness is re-proved HERE and passed as the handler's EmptinessProven bool only
    // when it is «Порожній» — never a flag the page passes through.
    Task<UsersResult<ReleaseKeysOutcomeView>> ReleaseEmptyDuplicateAsync(
        OperatorContext @operator, Guid phoneKeyedAccountId, string reason, CancellationToken cancellationToken);
}

// #6113 — no TelegramBindingTransferred field: the transfer runs asynchronously behind the outbox now
// (see MergeAsync), so this method can no longer report whether it happened by the time it returns.
public sealed record MergeAccountsOutcomeView(Guid MergeId, Guid SurvivorAccountId, Guid RetiredAccountId);

// #7008 — a release has no survivor and moves nothing, so the outcome carries only the account whose keys
// were freed; the page re-reads the duplicates report for the resulting state.
public sealed record ReleaseKeysOutcomeView(Guid ReleasedAccountId);
