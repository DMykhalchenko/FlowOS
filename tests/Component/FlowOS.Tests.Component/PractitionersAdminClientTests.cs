using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Hiding;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Hiding;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Practitioner.Application.PlatformAdmin;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The audit contract of the practitioner directory (#5980, ADR-0022): a search with a term is recorded
/// (masked) before rows come back and a failed write returns none; a list with no term writes nothing.
/// </summary>
public sealed class PractitionersAdminClientTests
{
    private readonly FakeAuditRepository _audit = new();
    private readonly FakePractitioners _practitioners = new();

    [Fact]
    public async Task ASearchWithATerm_WritesOneSearchEntry_BeforeReturningRows()
    {
        var result = await Client().ListAsync("  olena ", 0, Guid.NewGuid().ToString(), CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal("olena", _practitioners.LastTerm);
        var entry = Assert.Single(_audit.Added);
        Assert.Equal(OperatorAuditActions.PractitionersSearch, entry.Action);
        Assert.Equal(1, _audit.Saves);
    }

    [Fact]
    public async Task AListWithNoTerm_WritesNoEntry()
    {
        var result = await Client().ListAsync("   ", 0, Guid.NewGuid().ToString(), CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Null(_practitioners.LastTerm);
        Assert.Empty(_audit.Added);
    }

    [Fact]
    public async Task AFailedAuditWrite_ReturnsNoRows_AndSaysItWasTheAudit()
    {
        _audit.FailSave = true;

        var result = await Client().ListAsync("olena", 0, Guid.NewGuid().ToString(), CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Null(result.Value);
        Assert.Equal(PractitionersAdminClient.ErrorAuditFailed, result.Error);
    }

    [Fact]
    public async Task AFailedRead_IsAReadFailure_AndWritesNoEntryForAViewNobodySaw()
    {
        _practitioners.Fail = true;

        var result = await Client().ListAsync("olena", 0, Guid.NewGuid().ToString(), CancellationToken.None);

        Assert.Equal(PractitionersAdminClient.ErrorReadFailed, result.Error);
        Assert.Empty(_audit.Added);
    }

    [Fact]
    public async Task ACallerWithNoOperatorId_IsRefusedBeforeAnyRead()
    {
        var result = await Client().ListAsync("olena", 0, "not-a-guid", CancellationToken.None);

        Assert.Equal(PractitionersAdminClient.ErrorNoOperator, result.Error);
        Assert.Equal(0, _practitioners.Calls);
    }

    private PractitionersAdminClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IOperatorAuditRepository>(_audit);
        services.AddSingleton<IPlatformAdminPractitionerRepository>(_practitioners);
        services.AddSingleton<ISubjectHidingStore>(new FakeSubjectHidingStore());
        services.AddScoped<OperatorAuditTrail>();
        services.AddScoped<ListPractitionersForOperatorHandler>();
        return new PractitionersAdminClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PractitionersAdminClient>.Instance);
    }

    private sealed class FakePractitioners : IPlatformAdminPractitionerRepository
    {
        public string? LastTerm { get; private set; }

        public int Calls { get; private set; }

        public bool Fail { get; set; }

        public Task<PractitionerPage> ListAsync(string? term, int skip, int take, CancellationToken cancellationToken)
        {
            Calls++;
            LastTerm = term;
            return Fail
                ? throw new InvalidOperationException("boom")
                : Task.FromResult(new PractitionerPage([], 0, new Dictionary<PractitionerStatus, int>()));
        }
    }

    // No test here exercises the hidden set itself (PractitionersPageTests / CatalogueHideHandlerTests do) — this
    // fake exists only so the client's dependency resolves; it reports nothing hidden.
    private sealed class FakeSubjectHidingStore : ISubjectHidingStore
    {
        public Task<SubjectHiding?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult<SubjectHiding?>(null);
        public void Add(SubjectHiding hiding) { }
        public Task<IReadOnlySet<Guid>> CatalogueHiddenAmongAsync(IReadOnlyCollection<Guid> actorIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeAuditRepository : IOperatorAuditRepository
    {
        public List<OperatorAuditEntry> Added { get; } = [];

        public int Saves { get; private set; }

        public bool FailSave { get; set; }

        public void Add(OperatorAuditEntry entry) => Added.Add(entry);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            if (FailSave)
                throw new InvalidOperationException("db down");

            Saves++;
            return Task.CompletedTask;
        }

        public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<OperatorAuditEntry>>([]);

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }
}
