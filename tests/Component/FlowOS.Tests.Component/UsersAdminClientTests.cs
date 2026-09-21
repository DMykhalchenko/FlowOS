using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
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

    public UsersAdminClientTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IPersonAccountReader>(_reader);
        services.AddSingleton<IPlatformTelegramBindingAdminReader>(new FakeTelegramReader());
        services.AddSingleton<IPlatformAdminLookupAuditRepository>(_audit);
        services.AddScoped<RecordPlatformAdminLookupHandler>();
        _client = new UsersAdminClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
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
