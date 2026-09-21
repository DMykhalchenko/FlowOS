// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>
/// What the product can say about whether an account holds data. <see cref="Unknown"/> is not a soft
/// «Empty»: «Empty» is asserted only when every registered probe answered zero and a control passed
/// (spec → *The emptiness indicator*), and until the probe registry lands (#5879, second slice) nothing
/// can honestly assert it.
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
    EmptinessState Emptiness);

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
}

// Every step resolves what it needs from its OWN fresh DI child scope (#2453, ADR-0014): the identity
// reader, the Telegram reader and the audit writer live on different DbContexts, and one circuit-scoped
// context shared by overlapping reads is the crash this rule exists for.
public sealed class UsersAdminClient : IUsersAdminClient
{
    public const string ErrorAuditFailed = "users.audit_failed";
    public const string ErrorLookupFailed = "users.lookup_failed";

    // A capped list that reads as complete is a false completeness; the page says «показано N з M».
    internal const int LookupCap = 50;

    private readonly IServiceScopeFactory _scopeFactory;

    public UsersAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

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

        return UsersResult<UserLookupView>.Success(new UserLookupView(
            found.Kind,
            [.. found.Accounts.Select(a => ToView(a, bindings))],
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

            phones = [.. duplicatePhones.Select(d => new UserDuplicateGroup(
                d.PhoneMasked, [.. d.Accounts.Select(a => ToView(a, phoneBindings))]))];
            telegram = [.. duplicateTelegram.Select(d => new UserDuplicateGroup(
                PhoneMask.TelegramId(d.TelegramUserId),
                [.. d.Bindings.Select(b => telegramAccounts.FirstOrDefault(a => a.AccountId == b.ActorId))
                    .OfType<PersonAccount>()
                    .Select(a => ToView(a, d.Bindings))]))];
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

    private static UserAccountView ToView(PersonAccount account, IReadOnlyList<ActiveTelegramBindingView> bindings)
    {
        var mine = bindings.Where(b => b.ActorId == account.AccountId).ToList();
        return new UserAccountView(
            account,
            mine.Count,
            mine.Count == 0 ? null : mine.Max(b => b.ActivatedAtUtc),
            EmptinessState.Unknown);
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
