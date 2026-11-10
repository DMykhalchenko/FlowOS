using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Hiding;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Hiding;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;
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
    private readonly FakeMergeStore _mergeStore = new();
    private readonly FakeEmptinessCalculator _emptiness = new();

    private static readonly OperatorContext Operator = new(PlatformActorId.From(Guid.NewGuid()), "corr");

    public UsersAdminClientTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAccountControlStore>(_store);
        services.AddSingleton<ISubjectHidingStore>(new FakeHidingStore());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IOperatorAuditRepository>(_operatorAudit);
        services.AddScoped<OperatorAuditTrail>();
        services.AddSingleton<IAccountLockNotifier>(_notifier);
        services.AddScoped<AccountControlHandler>();
        services.AddSingleton<IPersonAccountReader>(_reader);
        services.AddSingleton<IPlatformTelegramBindingAdminReader>(new FakeTelegramReader());
        services.AddSingleton<IPlatformAdminLookupAuditRepository>(_audit);
        services.AddScoped<RecordPlatformAdminLookupHandler>();
        services.AddSingleton<IAccountMergeStore>(_mergeStore);
        services.AddScoped<ReleaseEmptyDuplicateHandler>();
        _client = new UsersAdminClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _emptiness);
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

        public Task<IReadOnlyList<Guid>> OperatorLockedAccountIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. Users.Values.Where(u => u.IsOperatorLocked).Select(u => u.Id)]);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeHidingStore : ISubjectHidingStore
    {
        private readonly List<SubjectHiding> _rows = [];

        public Task<SubjectHiding?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult(_rows.FirstOrDefault(r => r.ActorId == actorId));

        public void Add(SubjectHiding hiding) => _rows.Add(hiding);

        public Task<IReadOnlySet<Guid>> CatalogueHiddenAmongAsync(IReadOnlyCollection<Guid> actorIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());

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

    // ===== #7008 — action C (release empty duplicate's keys), through the client =====

    private (FlowOSUser PhoneUser, PersonAccount PhoneAcc, PersonAccount EmailAcc) SeedReleasePair()
    {
        var phoneUser = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671234521"));
        var phoneAcc = new PersonAccount(phoneUser.Id, AccountKeyShape.Phone, null, "+380 •• ••• 45 21", true, false);
        var emailAcc = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, "olena@example.com", "+380 •• ••• 45 21", true, true);
        _reader.Duplicates = [new DuplicatePhone("+380 •• ••• 45 21", [emailAcc, phoneAcc])];
        _mergeStore.Users[phoneUser.Id] = phoneUser;
        return (phoneUser, phoneAcc, emailAcc);
    }

    [Fact]
    public async Task Release_FreesTheEmptyPhoneKeyedDuplicate_WhenTheOtherHoldsARole()
    {
        var (phoneUser, _, emailAcc) = SeedReleasePair();
        _mergeStore.PrivilegedRoleHolders.Add(emailAcc.AccountId); // the OTHER account is why a merge cannot run
        _emptiness.States[phoneUser.Id] = EmptinessState.Empty;    // re-proved «Порожній» for the released side

        var result = await _client.ReleaseEmptyDuplicateAsync(
            Operator, phoneUser.Id, "real account should own the number, flowos-ops#1984", CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal(phoneUser.Id, result.Value!.ReleasedAccountId);
        Assert.True(phoneUser.IsKeysReleased);
        Assert.Contains(phoneUser.Id, _mergeStore.DeletedLogins); // §10 — the duplicate's external logins are deleted
        Assert.Equal(OperatorAuditActions.UsersReleaseKeys, Assert.Single(_operatorAudit.Entries).Action);
    }

    // The emptiness re-proof is composed in the client; «Невідомо» refuses BEFORE the handler runs, so the
    // account is never touched and nothing is audited (spec → Repair actions → C, server-side re-proof).
    [Fact]
    public async Task Release_RefusesUnknownEmptiness_WithoutTouchingTheAccount()
    {
        var (phoneUser, _, emailAcc) = SeedReleasePair();
        _mergeStore.PrivilegedRoleHolders.Add(emailAcc.AccountId);
        // emptiness left at its Unknown default

        var result = await _client.ReleaseEmptyDuplicateAsync(
            Operator, phoneUser.Id, "a reason long enough to pass", CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal("identity_repair.emptiness_unknown", result.Error);
        Assert.False(phoneUser.IsKeysReleased);
        Assert.Empty(_operatorAudit.Entries);
    }

    // §9 forbids releasing an account that itself holds a role — the handler re-proves this and refuses;
    // the key is never released.
    [Fact]
    public async Task Release_RefusesWhenTheEmptyAccountItselfHoldsARole()
    {
        var (phoneUser, _, _) = SeedReleasePair();
        _mergeStore.PrivilegedRoleHolders.Add(phoneUser.Id); // the TARGET holds a role
        _emptiness.States[phoneUser.Id] = EmptinessState.Empty;

        var result = await _client.ReleaseEmptyDuplicateAsync(
            Operator, phoneUser.Id, "a reason long enough to pass", CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal("identity_repair.role_conflict", result.Error);
        Assert.False(phoneUser.IsKeysReleased);
    }

    // The duplicates report must carry the privileged-role hint per account, or the page cannot tell when a
    // merge is role-conflict-refused (and so when action C is the available repair).
    [Fact]
    public async Task DuplicatesReport_CarriesThePrivilegedRoleHint_PerAccount()
    {
        var emailAcc = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Email, "olena@example.com", "+380 •• ••• 45 21", true, true);
        var phoneAcc = new PersonAccount(Guid.NewGuid(), AccountKeyShape.Phone, null, "+380 •• ••• 45 21", true, false);
        _reader.Duplicates = [new DuplicatePhone("+380 •• ••• 45 21", [emailAcc, phoneAcc])];
        _mergeStore.PrivilegedRoleHolders.Add(emailAcc.AccountId);

        var result = await _client.GetDuplicatesAsync("operator-1", CancellationToken.None);

        Assert.True(result.Ok);
        var group = Assert.Single(result.Value!.Phones);
        Assert.True(group.Accounts.Single(a => a.Account.AccountId == emailAcc.AccountId).HoldsPrivilegedRole);
        Assert.False(group.Accounts.Single(a => a.Account.AccountId == phoneAcc.AccountId).HoldsPrivilegedRole);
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

    // #5879 second slice — lookup/duplicate scenarios pass an operator id ("operator-1") that fails
    // Guid.TryParse, so ComputeEmptinessAsync short-circuits to Unknown without calling this. The release
    // scenarios pass a parseable operator (the Operator guid), so they DO reach it: States lets them stage
    // «Порожній» per account; anything unstaged stays Unknown, the honest default.
    private sealed class FakeEmptinessCalculator : IEmptinessCalculator
    {
        public Dictionary<Guid, EmptinessState> States { get; } = [];

        public Task<EmptinessState> ComputeAsync(Guid accountId, Guid operatorAccountId, CancellationToken cancellationToken)
            => Task.FromResult(States.GetValueOrDefault(accountId, EmptinessState.Unknown));

        public Task<IReadOnlyDictionary<Guid, EmptinessState>> ComputeManyAsync(
            IReadOnlyCollection<Guid> accountIds, Guid operatorAccountId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<Guid, EmptinessState>>(
                accountIds.ToDictionary(id => id, id => States.GetValueOrDefault(id, EmptinessState.Unknown)));
    }

    // #7008 — the Platform-module data the release handler and the duplicates report's role hint read.
    private sealed class FakeMergeStore : IAccountMergeStore
    {
        public Dictionary<Guid, FlowOSUser> Users { get; } = [];
        public HashSet<Guid> PrivilegedRoleHolders { get; } = [];
        public List<Guid> DeletedLogins { get; } = [];
        public bool Throw { get; set; }

        public Task<FlowOSUser?> FindAsync(Guid accountId, CancellationToken cancellationToken)
            => Task.FromResult(Users.GetValueOrDefault(accountId));

        public Task<bool> HasMergeInProgressAsync(Guid accountIdA, Guid accountIdB, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<bool> HasMergeInProgressInvolvingAsync(Guid accountId, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<bool> HasPrivilegedRoleConflictAsync(Guid survivorAccountId, Guid retiredAccountId, CancellationToken cancellationToken)
            => Task.FromResult(PrivilegedRoleHolders.Contains(survivorAccountId) || PrivilegedRoleHolders.Contains(retiredAccountId));

        public Task<bool> HasPrivilegedRoleAsync(Guid accountId, CancellationToken cancellationToken)
            => Throw ? throw new InvalidOperationException("merge store down") : Task.FromResult(PrivilegedRoleHolders.Contains(accountId));

        public Task MoveExternalLoginsAsync(Guid survivorAccountId, Guid retiredAccountId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task DeleteExternalLoginsAsync(Guid accountId, CancellationToken cancellationToken)
        {
            DeletedLogins.Add(accountId);
            return Task.CompletedTask;
        }

        public void Add(AccountMerge merge) { }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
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
