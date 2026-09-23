// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Commands;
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
    bool IsLastUsablePlatformOwner = false);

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
    // which one is the survivor; that is DEC-116's rule (the phone-keyed account), re-derived here from the
    // live report, not from what the page happened to render.
    Task<UsersResult<MergeAccountsOutcomeView>> MergeAsync(
        OperatorContext @operator, Guid accountIdA, Guid accountIdB, string reason, CancellationToken cancellationToken);
}

/// <param name="TelegramBindingTransferred">Whether the retired account had an active Telegram binding to
/// move — not every merged pair does, so false is an ordinary outcome, not a partial failure.</param>
public sealed record MergeAccountsOutcomeView(
    Guid MergeId, Guid SurvivorAccountId, Guid RetiredAccountId, bool TelegramBindingTransferred);

// Every step resolves what it needs from its OWN fresh DI child scope (#2453, ADR-0014): the identity
// reader, the Telegram reader and the audit writer live on different DbContexts, and one circuit-scoped
// context shared by overlapping reads is the crash this rule exists for.
public sealed class UsersAdminClient : IUsersAdminClient
{
    public const string ErrorAuditFailed = "users.audit_failed";
    public const string ErrorLookupFailed = "users.lookup_failed";
    public const string ErrorControlFailed = "users.control_failed";

    // A capped list that reads as complete is a false completeness; the page says «показано N з M».
    internal const int LookupCap = 50;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEmptinessCalculator _emptiness;

    public UsersAdminClient(IServiceScopeFactory scopeFactory, IEmptinessCalculator emptiness)
    {
        _scopeFactory = scopeFactory;
        _emptiness = emptiness;
    }

    public async Task<UsersResult<UserLookupView>> FindAsync(
        string term, string operatorId, CancellationToken cancellationToken)
    {
        PersonLookupResult found;
        IReadOnlyList<ActiveTelegramBindingView> bindings;
        try
        {
            found = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPersonAccountReader>().FindAsync(term, LookupCap, ct), cancellationToken);
            bindings = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPlatformTelegramBindingAdminReader>()
                    .ListActiveForActorsAsync([.. found.Accounts.Select(a => a.AccountId)], ct),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return UsersResult<UserLookupView>.Fail(ErrorLookupFailed);
        }

        // The audit is written BEFORE the result is handed back: an unaudited read of a person is exactly
        // what the record exists to prevent, so a failed write fails the lookup instead of being logged.
        if (!await TryAuditAsync(operatorId, found.Kind, [.. found.Accounts.Select(a => a.AccountId)], cancellationToken))
            return UsersResult<UserLookupView>.Fail(ErrorAuditFailed);

        // One question per account, asked once here so the row can say WHY «Заблокувати» is unavailable
        // instead of offering it and refusing after the click (the spec's disabled-with-reason rule). It is a
        // HINT: the server re-proves it in the request that acts, so a hint that could not be computed leaves
        // the key enabled and lets that check refuse — it must not fail a lookup that otherwise succeeded.
        var lastOwners = new HashSet<Guid>();
        foreach (var account in found.Accounts)
        {
            try
            {
                if (await WithScope(
                        (sp, ct) => sp.GetRequiredService<IAccountControlStore>().IsLastUsablePlatformOwnerAsync(account.AccountId, ct),
                        cancellationToken))
                    lastOwners.Add(account.AccountId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Deliberately silent: see above. The authoritative check runs when the control does.
            }
        }

        var emptiness = await ComputeEmptinessAsync(found.Accounts.Select(a => a.AccountId), operatorId, cancellationToken);

        return UsersResult<UserLookupView>.Success(new UserLookupView(
            found.Kind,
            [.. found.Accounts.Select(a => ToView(a, bindings) with
            {
                IsLastUsablePlatformOwner = lastOwners.Contains(a.AccountId),
                Emptiness = emptiness.GetValueOrDefault(a.AccountId, EmptinessState.Unknown),
            })],
            found.TotalMatches));
    }

    public async Task<UsersResult<UserDuplicatesView>> GetDuplicatesAsync(
        string operatorId, CancellationToken cancellationToken)
    {
        List<UserDuplicateGroup> phones;
        List<UserDuplicateGroup> telegram;
        try
        {
            var duplicatePhones = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPersonAccountReader>().ListDuplicatePhonesAsync(ct), cancellationToken);
            var duplicateTelegram = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPlatformTelegramBindingAdminReader>()
                    .ListUsersActiveUnderMultipleActorsAsync(ct),
                cancellationToken);

            var telegramActorIds = duplicateTelegram.SelectMany(d => d.Bindings).Select(b => b.ActorId).Distinct().ToList();
            var telegramAccounts = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPersonAccountReader>().FindByIdsAsync(telegramActorIds, ct),
                cancellationToken);

            var phoneActorIds = duplicatePhones.SelectMany(d => d.Accounts).Select(a => a.AccountId).Distinct().ToList();
            var phoneBindings = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPlatformTelegramBindingAdminReader>()
                    .ListActiveForActorsAsync(phoneActorIds, ct),
                cancellationToken);

            var duplicateAccountIds = duplicatePhones.SelectMany(d => d.Accounts).Select(a => a.AccountId)
                .Concat(telegramAccounts.Select(a => a.AccountId))
                .Distinct()
                .ToList();
            var emptiness = await ComputeEmptinessAsync(duplicateAccountIds, operatorId, cancellationToken);

            phones = [.. duplicatePhones.Select(d => new UserDuplicateGroup(
                d.PhoneMasked,
                [.. d.Accounts.Select(a => ToView(a, phoneBindings) with
                {
                    Emptiness = emptiness.GetValueOrDefault(a.AccountId, EmptinessState.Unknown),
                })]))];
            telegram = [.. duplicateTelegram.Select(d => new UserDuplicateGroup(
                PhoneMask.TelegramId(d.TelegramUserId),
                [.. d.Bindings.Select(b => telegramAccounts.FirstOrDefault(a => a.AccountId == b.ActorId))
                    .OfType<PersonAccount>()
                    .Select(a => ToView(a, d.Bindings) with
                    {
                        Emptiness = emptiness.GetValueOrDefault(a.AccountId, EmptinessState.Unknown),
                    })]))];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return UsersResult<UserDuplicatesView>.Fail(ErrorLookupFailed);
        }

        var ids = phones.Concat(telegram).SelectMany(g => g.Accounts).Select(v => v.Account.AccountId).Distinct().ToList();
        if (!await TryAuditAsync(operatorId, PlatformAdminLookupKind.DuplicatesReport, ids, cancellationToken))
            return UsersResult<UserDuplicatesView>.Fail(ErrorAuditFailed);

        return UsersResult<UserDuplicatesView>.Success(new UserDuplicatesView(phones, telegram, DateTimeOffset.UtcNow));
    }

    public Task<UsersResult<AccountControlResult>> LockAsync(
        OperatorContext @operator, Guid accountId, AccountLockKind? kind, string reason, CancellationToken cancellationToken) =>
        ControlAsync(h => h.LockAsync(new LockAccountCommand(@operator, accountId, kind, reason), cancellationToken), cancellationToken);

    public Task<UsersResult<AccountControlResult>> UnlockAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken) =>
        ControlAsync(h => h.UnlockAsync(new UnlockAccountCommand(@operator, accountId, reason), cancellationToken), cancellationToken);

    public Task<UsersResult<AccountControlResult>> RevokeAllSessionsAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken) =>
        ControlAsync(h => h.RevokeAllSessionsAsync(new RevokeAllSessionsCommand(@operator, accountId, reason), cancellationToken), cancellationToken);

    public Task<UsersResult<AccountControlResult>> MarkInternalAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken) =>
        ControlAsync(h => h.MarkInternalAsync(new MarkAccountInternalCommand(@operator, accountId, reason), cancellationToken), cancellationToken);

    public Task<UsersResult<AccountControlResult>> ClearInternalAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken) =>
        ControlAsync(h => h.ClearInternalAsync(new ClearAccountInternalCommand(@operator, accountId, reason), cancellationToken), cancellationToken);

    public async Task<UsersResult<AccountControlResult>> RevokeTelegramBindingAsync(
        OperatorContext @operator, Guid accountId, string reason, CancellationToken cancellationToken)
    {
        try
        {
            await WithScope(async (sp, ct) =>
            {
                var command = new FlowOS.Modules.Telegram.Application.Commands.RevokePlatformTelegramBindingByOperatorCommand(
                    @operator.Actor, accountId, reason);
                await sp.GetRequiredService<FlowOS.Modules.Telegram.Application.Commands.RevokePlatformTelegramBindingByOperatorHandler>()
                    .HandleAsync(command, ct).ConfigureAwait(false);
                return true;
            }, cancellationToken).ConfigureAwait(false);
            return UsersResult<AccountControlResult>.Success(new AccountControlResult(AccountNotificationOutcome.NotApplicable));
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return UsersResult<AccountControlResult>.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return UsersResult<AccountControlResult>.Fail(ErrorControlFailed);
        }
    }

    public async Task<UsersResult<MergeAccountsOutcomeView>> MergeAsync(
        OperatorContext @operator, Guid accountIdA, Guid accountIdB, string reason, CancellationToken cancellationToken)
    {
        try
        {
            // Re-resolve the pair from the LIVE duplicate report, never from what the page rendered
            // earlier (spec → Repair actions → "server-side re-proof").
            var duplicatePhones = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPersonAccountReader>().ListDuplicatePhonesAsync(ct), cancellationToken);
            var group = duplicatePhones.FirstOrDefault(g =>
                g.Accounts.Count == 2
                && g.Accounts.Any(a => a.AccountId == accountIdA)
                && g.Accounts.Any(a => a.AccountId == accountIdB));
            if (group is null)
                return UsersResult<MergeAccountsOutcomeView>.Fail("identity_repair.not_a_pair");

            var phoneKeyed = group.Accounts.Where(a => a.KeyShape == AccountKeyShape.Phone).ToList();
            if (phoneKeyed.Count != 1)
                return UsersResult<MergeAccountsOutcomeView>.Fail("identity_repair.no_phone_keyed_survivor");
            var survivorAccount = phoneKeyed[0];
            var retiredAccount = group.Accounts.Single(a => a.AccountId != survivorAccount.AccountId);

            // Emptiness and the practitioner-profile conflict are cross-module reads composed HERE, in the
            // Web layer (ADR-0014) — MergeAccountsHandler only re-proves what the Platform module alone
            // can answer (role/tenant-owner conflict, merge-in-progress).
            var emptiness = await ComputeEmptinessAsync([retiredAccount.AccountId], @operator.Actor.Value.ToString(), cancellationToken);
            if (emptiness.GetValueOrDefault(retiredAccount.AccountId, EmptinessState.Unknown) == EmptinessState.Unknown)
                return UsersResult<MergeAccountsOutcomeView>.Fail("identity_repair.emptiness_unknown");

            var survivorHasProfile = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPractitionerProfileConflictProbe>()
                    .HasProfileAsync(PlatformActorId.From(survivorAccount.AccountId), ct),
                cancellationToken);
            var retiredHasProfile = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPractitionerProfileConflictProbe>()
                    .HasProfileAsync(PlatformActorId.From(retiredAccount.AccountId), ct),
                cancellationToken);
            if (survivorHasProfile && retiredHasProfile)
                return UsersResult<MergeAccountsOutcomeView>.Fail("identity_repair.practitioner_profile_conflict");

            var mergeResult = await WithScope(
                (sp, ct) => sp.GetRequiredService<MergeAccountsHandler>().HandleAsync(
                    new MergeAccountsCommand(@operator, survivorAccount.AccountId, retiredAccount.AccountId, reason), ct),
                cancellationToken);

            // Behind its own outbox-style step, same as the other five sibling modules (#6090-6095) will
            // be — but reached synchronously here because it lives in a module (Telegram) this Web-layer
            // composition can already call directly, and DEC-137 §4's own copy ("merge completed
            // synchronously") assumes this step ran.
            var telegramBindings = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPlatformTelegramBindingRepository>()
                    .ListActiveByActorAsync(PlatformActorId.From(retiredAccount.AccountId), ct),
                cancellationToken);
            var hadBinding = telegramBindings.Count > 0;
            if (hadBinding)
            {
                await WithScope(async (sp, ct) =>
                {
                    await sp.GetRequiredService<TransferPlatformTelegramBindingOnMergeHandler>().HandleAsync(
                        new TransferPlatformTelegramBindingOnMergeCommand(survivorAccount.AccountId, retiredAccount.AccountId), ct)
                        .ConfigureAwait(false);
                    return true;
                }, cancellationToken).ConfigureAwait(false);
            }

            return UsersResult<MergeAccountsOutcomeView>.Success(new MergeAccountsOutcomeView(
                mergeResult.MergeId, survivorAccount.AccountId, retiredAccount.AccountId, hadBinding));
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return UsersResult<MergeAccountsOutcomeView>.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return UsersResult<MergeAccountsOutcomeView>.Fail(ErrorControlFailed);
        }
    }

    // The handler, the account store and the audit trail share ONE scope here on purpose — the change and its
    // audit entry commit in one transaction — so this is the single place an action resolves them.
    private async Task<UsersResult<AccountControlResult>> ControlAsync(
        Func<AccountControlHandler, Task<AccountControlResult>> act, CancellationToken cancellationToken)
    {
        try
        {
            var result = await WithScope(
                (sp, _) => act(sp.GetRequiredService<AccountControlHandler>()), cancellationToken);
            return UsersResult<AccountControlResult>.Success(result);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return UsersResult<AccountControlResult>.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return UsersResult<AccountControlResult>.Fail(ErrorControlFailed);
        }
    }

    private static UserAccountView ToView(PersonAccount account, IReadOnlyList<ActiveTelegramBindingView> bindings)
    {
        var mine = bindings.Where(b => b.ActorId == account.AccountId).ToList();
        return new UserAccountView(
            account,
            mine.Count,
            mine.Count == 0 ? null : mine.Max(b => b.ActivatedAtUtc),
            EmptinessState.Unknown);
    }

    // The operator id the page passes is already the operator's own account guid as a string
    // (UsersPage.IsOwnAccount parses it the same way) — never an arbitrary audit label. An id that fails
    // to parse degrades every account in the batch to Unknown rather than guessing whose account it is.
    private async Task<IReadOnlyDictionary<Guid, EmptinessState>> ComputeEmptinessAsync(
        IEnumerable<Guid> accountIds, string operatorId, CancellationToken cancellationToken)
    {
        var ids = accountIds.Distinct().ToList();
        if (ids.Count == 0 || !Guid.TryParse(operatorId, out var operatorGuid))
            return ids.ToDictionary(id => id, _ => EmptinessState.Unknown);

        try
        {
            // Not routed through WithScope: IEmptinessCalculator holds only an IServiceScopeFactory of
            // its own (like this client), never a DbContext across the circuit scope — it opens its own
            // fresh child scope per probe batch internally (ADR-0014).
            return await _emptiness.ComputeManyAsync(ids, operatorGuid, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ids.ToDictionary(id => id, _ => EmptinessState.Unknown);
        }
    }

    private async Task<bool> TryAuditAsync(
        string operatorId, PlatformAdminLookupKind kind, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        try
        {
            await WithScope(async (sp, ct) =>
            {
                await sp.GetRequiredService<RecordPlatformAdminLookupHandler>()
                    .HandleAsync(new RecordPlatformAdminLookupCommand(operatorId, kind, ids), ct);
                return true;
            }, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    private async Task<T> WithScope<T>(Func<IServiceProvider, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await work(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
    }
}
