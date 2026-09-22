using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #5879 — the composition the page cannot state for itself: what is audited, what is NOT, and that a
/// failed audit fails the lookup instead of being logged and forgotten.
/// </summary>
public sealed class UsersAdminClientTests
{
    private const string Term = "olena.secret@example.com";

    private readonly FakeReader _reader = new();
    private readonly FakeAuditRepository _audit = new();
    private readonly UsersAdminClient _client;
    private readonly FakeControlStore _store = new();
    private readonly FakeOperatorAudit _operatorAudit = new();
    private readonly FakeNotifier _notifier = new();

    private static readonly OperatorContext Operator = new(PlatformActorId.From(Guid.NewGuid()), "corr");

    public UsersAdminClientTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAccountControlStore>(_store);
        services.AddSingleton<IOperatorAuditRepository>(_operatorAudit);
        services.AddScoped<OperatorAuditTrail>();
        services.AddSingleton<IAccountLockNotifier>(_notifier);
        services.AddScoped<AccountControlHandler>();
        services.AddSingleton<IPersonAccountReader>(_reader);
        services.AddSingleton<IPlatformTelegramBindingAdminReader>(new FakeTelegramReader());
        services.AddSingleton<IPlatformAdminLookupAuditRepository>(_audit);
        services.AddScoped<RecordPlatformAdminLookupHandler>();
        _client = new UsersAdminClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FakeEmptinessCalculator());
    }

    [Fact]
    public async Task Lookup_RecordsWhoWasFound_ButNeverTheTermTypedToFindThem()
    {
        var account = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, "olena@example.com", null, false, true);
        _reader.Result = new PersonLookupResult(PlatformAdminLookupKind.Email, [account], 1);

        var result = await _client.FindAsync(Term, "operator-1", CancellationToken.None);

        Assert.True(result.Ok);
        var row = Assert.Single(_audit.Added);
        Assert.Equal("operator-1", row.Operator);
        Assert.Equal(PlatformAdminLookupKind.Email, row.Kind);
        Assert.Equal([account.AccountId], row.MatchedAccountIds);
        // The raw term is personal data in its own right; no string the row holds may contain any of it.
        Assert.DoesNotContain(
            typeof(PlatformAdminLookupAudit).GetProperties().Where(p => p.PropertyType == typeof(string)),
            p => ((string?)p.GetValue(row))?.Contains("secret", StringComparison.OrdinalIgnoreCase) == true);
    }

    // ===== #5976 — the account controls, through the client =====

    private static FlowOSUser NewUser() =>
        FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), "person@example.com");

    [Fact]
    public async Task Lookup_FlagsTheLastUsablePlatformOwner_SoTheRowCanSayWhyLockIsUnavailable()
    {
        var owner = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, "owner@example.com", null, false, true);
        var other = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, "other@example.com", null, false, true);
        _reader.Result = new PersonLookupResult(PlatformAdminLookupKind.Email, [owner, other], 2);
        _store.LastOwners.Add(owner.AccountId);

        var result = await _client.FindAsync(Term, "operator-1", CancellationToken.None);

        Assert.True(result.Value!.Accounts.Single(a => a.Account.AccountId == owner.AccountId).IsLastUsablePlatformOwner);
        Assert.False(result.Value.Accounts.Single(a => a.Account.AccountId == other.AccountId).IsLastUsablePlatformOwner);
    }

    // The hint is not the authority — the server re-proves it — so failing to compute it must not take down a
    // lookup that otherwise worked.
    [Fact]
    public async Task Lookup_StillSucceeds_WhenTheLastOwnerHintCannotBeComputed()
    {
        var account = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, "olena@example.com", null, false, true);
        _reader.Result = new PersonLookupResult(PlatformAdminLookupKind.Email, [account], 1);
        _store.Throw = true;

        var result = await _client.FindAsync(Term, "operator-1", CancellationToken.None);

        Assert.True(result.Ok);
        Assert.False(Assert.Single(result.Value!.Accounts).IsLastUsablePlatformOwner);
    }

    [Fact]
    public async Task Lock_Succeeds_AndReturnsWhatBecameOfTheMessageToThePerson()
    {
        var user = NewUser();
        _store.Users[user.Id] = user;
        _notifier.Outcome = AccountNotificationOutcome.NoChannel;

        var result = await _client.LockAsync(
            Operator, user.Id, AccountLockKind.Violation, "spam sent in the studio's name", CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal(AccountNotificationOutcome.NoChannel, result.Value!.Notification);
        Assert.True(user.IsOperatorLocked);
        Assert.Equal(OperatorAuditActions.UsersLock, Assert.Single(_operatorAudit.Entries).Action);
    }

    // A refusal is an ANSWER the sheet words, not an exception the circuit has to survive.
    [Fact]
    public async Task ARefusedControl_ComesBackAsTheTypedKey_AndChangesNothing()
    {
        var self = NewUser();
        self.Id = Operator.Actor.Value;
        _store.Users[self.Id] = self;

        var result = await _client.LockAsync(
            Operator, self.Id, AccountLockKind.Violation, "spam sent in the studio's name", CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal("identity_control.cannot_lock_self", result.Error);
        Assert.False(self.IsOperatorLocked);
        Assert.Empty(_operatorAudit.Entries);
    }

    [Fact]
    public async Task AnUnexpectedFailure_ReadsAsTheGenericControlFailure_NeverAsAnUnhandledException()
    {
        var user = NewUser();
        _store.Users[user.Id] = user;
        _store.Throw = true;

        var result = await _client.RevokeAllSessionsAsync(
            Operator, user.Id, "suspected leak of the session", CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(UsersAdminClient.ErrorControlFailed, result.Error);
    }

    private sealed class FakeControlStore : IAccountControlStore
    {
        public Dictionary<Guid, FlowOSUser> Users { get; } = [];
        public HashSet<Guid> LastOwners { get; } = [];
        public bool Throw { get; set; }

        public Task<FlowOSUser?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
            Throw ? throw new NullReferenceException("store down") : Task.FromResult(Users.GetValueOrDefault(accountId));

        public Task<bool> IsLastUsablePlatformOwnerAsync(Guid accountId, CancellationToken cancellationToken) =>
            Throw ? throw new NullReferenceException("store down") : Task.FromResult(LastOwners.Contains(accountId));

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeOperatorAudit : IOperatorAuditRepository
    {
        public List<OperatorAuditEntry> Entries { get; } = [];

        public void Add(OperatorAuditEntry entry) => Entries.Add(entry);
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OperatorAuditEntry>>(Entries);
        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private sealed class FakeNotifier : IAccountLockNotifier
    {
        public AccountNotificationOutcome Outcome { get; set; } = AccountNotificationOutcome.Sent;

        public Task<AccountNotificationOutcome> NotifyLockedAsync(Guid accountId, AccountLockKind kind, string? reason, CancellationToken cancellationToken) =>
            Task.FromResult(Outcome);

        public Task<AccountNotificationOutcome> NotifyUnlockedAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(Outcome);
    }

    [Fact]
    public async Task AFailedAuditWrite_FailsTheLookup_AndReturnsNoAccounts()
    {
        _reader.Result = new PersonLookupResult(
            PlatformAdminLookupKind.Email,
            [new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, "olena@example.com", null, false, true)],
            1);
        _audit.FailOnSave = true;

        var result = await _client.FindAsync(Term, "operator-1", CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(UsersAdminClient.ErrorAuditFailed, result.Error);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task AFailedRead_IsALookupFailure_AndWritesNoAuditRow()
    {
        _reader.Throw = true;

        var result = await _client.FindAsync(Term, "operator-1", CancellationToken.None);

        Assert.Equal(UsersAdminClient.ErrorLookupFailed, result.Error);
        Assert.Empty(_audit.Added);
    }

    [Fact]
    public async Task EveryAccount_IsUnknown_UntilTheProbeRegistryExists()
    {
        _reader.Result = new PersonLookupResult(
            PlatformAdminLookupKind.Email,
            [new PersonAccount(Guid.NewGuid(), AccountKeyShape.Phone, null, "+380 •• ••• 45 21", true, false)],
            1);

        var result = await _client.FindAsync(Term, "operator-1", CancellationToken.None);

        Assert.Equal(EmptinessState.Unknown, Assert.Single(result.Value!.Accounts).Emptiness);
    }

    [Fact]
    public async Task DuplicatesReport_IsAuditedOncePerLoad_WithEveryAccountItNamed()
    {
        var a = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, "a@example.com", "+380 •• ••• 45 21", true, true);
        var b = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Phone, null, "+380 •• ••• 45 21", true, false);
        _reader.Duplicates = [new DuplicatePhone("+380 •• ••• 45 21", [a, b])];

        var result = await _client.GetDuplicatesAsync("operator-1", CancellationToken.None);

        Assert.True(result.Ok);
        var row = Assert.Single(_audit.Added);
        Assert.Equal(PlatformAdminLookupKind.DuplicatesReport, row.Kind);
        Assert.Equal(2, row.MatchCount);
    }

    private sealed class FakeReader : IPersonAccountReader
    {
        public PersonLookupResult Result { get; set; } = new(PlatformAdminLookupKind.Email, [], 0);
        public IReadOnlyList<DuplicatePhone> Duplicates { get; set; } = [];
        public bool Throw { get; set; }

        public Task<PersonLookupResult> FindAsync(string term, int cap, CancellationToken cancellationToken)
            => Throw ? throw new InvalidOperationException("boom") : Task.FromResult(Result);

        public Task<IReadOnlyList<PersonAccount>> FindByIdsAsync(IReadOnlyCollection<Guid> accountIds, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PersonAccount>>([]);

        public Task<IReadOnlyList<DuplicatePhone>> ListDuplicatePhonesAsync(CancellationToken cancellationToken)
            => Task.FromResult(Duplicates);
    }

    private sealed class FakeTelegramReader : IPlatformTelegramBindingAdminReader
    {
        public Task<IReadOnlyList<ActiveTelegramBindingView>> ListActiveForActorsAsync(
            IReadOnlyCollection<Guid> actorIds, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ActiveTelegramBindingView>>([]);

        public Task<IReadOnlyList<DuplicateTelegramUser>> ListUsersActiveUnderMultipleActorsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<DuplicateTelegramUser>>([]);
    }

    // #5879 second slice — every scenario here passes an operator id ("operator-1") that fails
    // Guid.TryParse, so UsersAdminClient.ComputeEmptinessAsync never actually calls this: it is a stub
    // to satisfy the constructor, not exercised by any assertion in this file.
    private sealed class FakeEmptinessCalculator : IEmptinessCalculator
    {
        public Task<EmptinessState> ComputeAsync(Guid accountId, Guid operatorAccountId, CancellationToken cancellationToken)
            => Task.FromResult(EmptinessState.Unknown);

        public Task<IReadOnlyDictionary<Guid, EmptinessState>> ComputeManyAsync(
            IReadOnlyCollection<Guid> accountIds, Guid operatorAccountId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<Guid, EmptinessState>>(
                accountIds.ToDictionary(id => id, _ => EmptinessState.Unknown));
    }

    private sealed class FakeAuditRepository : IPlatformAdminLookupAuditRepository
    {
        public List<PlatformAdminLookupAudit> Added { get; } = [];
        public bool FailOnSave { get; set; }

        public Task AddAsync(PlatformAdminLookupAudit audit, CancellationToken cancellationToken)
        {
            Added.Add(audit);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => FailOnSave ? throw new InvalidOperationException("db down") : Task.CompletedTask;

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }
}
