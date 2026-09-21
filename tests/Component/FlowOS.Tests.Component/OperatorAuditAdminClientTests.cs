using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #5973 — what the audit-log page cannot state for itself: that paging runs past one page and says whether
/// it is complete, that a refused audit write returns no rows (and is told apart from a failed read), and that
/// a failed name look-up degrades the row rather than the page.
/// </summary>
public sealed class OperatorAuditAdminClientTests
{
    private static readonly OperatorContext Operator = new(PlatformActorId.From(Guid.NewGuid()));

    private readonly FakeAuditRepository _audit = new();
    private readonly IPersonAccountReader _people = Substitute.For<IPersonAccountReader>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();

    [Fact]
    public async Task Paging_RunsPastOnePage_AndSaysWhetherMoreFollows()
    {
        for (var i = 0; i < 120; i++)
            _audit.Entries.Add(Entry(at: DateTimeOffset.UtcNow.AddMinutes(-i)));

        var first = await Client().ListAsync(Operator, new OperatorAuditFilter(), skip: 0, null, CancellationToken.None);
        await Task.Delay(TimeSpan.FromMilliseconds(5)); // a page turn is a person clicking, not back-to-back calls
        var second = await Client().ListAsync(Operator, new OperatorAuditFilter(), skip: OperatorAuditAdminClient.PageSize, asOfUtc: first.Value!.AsOfUtc, CancellationToken.None);
        await Task.Delay(TimeSpan.FromMilliseconds(5));
        var last = await Client().ListAsync(Operator, new OperatorAuditFilter(), skip: 2 * OperatorAuditAdminClient.PageSize, asOfUtc: first.Value!.AsOfUtc, CancellationToken.None);

        var page1 = first.Value!;
        var page2 = second.Value!;
        var page3 = last.Value!;
        Assert.Equal(OperatorAuditAdminClient.PageSize, page1.Items.Count);
        Assert.True(page1.HasMore);
        Assert.Equal(OperatorAuditAdminClient.PageSize, page2.Items.Count);
        Assert.True(page2.HasMore);
        // The last page must say it is the end rather than end silently.
        Assert.False(page3.HasMore);
        // Read against the first page's snapshot: 120 entries plus the first page's OWN view entry, and none of the
        // view entries the later page loads wrote — those would shift every row and repeat one per page turn.
        Assert.Equal(121 - 2 * OperatorAuditAdminClient.PageSize, page3.Items.Count);
        Assert.Equal(page1.AsOfUtc, page3.AsOfUtc);
        var ids = page1.Items.Concat(page2.Items).Concat(page3.Items).Select(i => i.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(2 * OperatorAuditAdminClient.PageSize, page3.Skip);
    }

    [Fact]
    public async Task EveryLoad_WritesItsOwnViewEntry()
    {
        var result = await Client().ListAsync(Operator, new OperatorAuditFilter(), 0, null, CancellationToken.None);

        Assert.True(result.Ok);
        var view = Assert.Single(_audit.Entries, e => e.Action == OperatorAuditActions.AuditView);
        Assert.Equal(Operator.Actor, view.ActorId);
        Assert.Equal(OperatorAuditSubjectKind.AuditLog, view.SubjectKind);
    }

    [Fact]
    public async Task ARefusedAuditWrite_ReturnsNoRows_AndIsNotAReadFailure()
    {
        _audit.Entries.Add(Entry());
        _audit.FailOnSave = true;

        var result = await Client().ListAsync(Operator, new OperatorAuditFilter(), 0, null, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(OperatorAuditAdminClient.ErrorAuditFailed, result.Error);
        Assert.Null(result.Value);
        Assert.Equal(0, _audit.ListCalls);
    }

    [Fact]
    public async Task AFailedRead_IsAReadFailure_NotAnEmptyLog()
    {
        _audit.ThrowOnList = true;

        var result = await Client().ListAsync(Operator, new OperatorAuditFilter(), 0, null, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(OperatorAuditAdminClient.ErrorReadFailed, result.Error);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task SentinelActors_AreKinds_NotIds()
    {
        var studio = Guid.NewGuid();
        _audit.Entries.Add(OperatorAuditEntry.RecordRetentionSweep(3, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        _audit.Entries.Add(OperatorAuditEntry.RecordStudioSettingsUpdate("seed", studio, DateTimeOffset.UtcNow));

        var page = (await Client().ListAsync(Operator, new OperatorAuditFilter(), 0, null, CancellationToken.None)).Value!;

        var sweep = Assert.Single(page.Items, e => e.Action == OperatorAuditActions.RetentionSweep);
        Assert.Equal(AuditActorKind.System, sweep.Actor.Kind);
        var settings = Assert.Single(page.Items, e => e.Action == OperatorAuditActions.TenantsSettingsUpdate);
        Assert.Equal(AuditActorKind.Recorded, settings.Actor.Kind);
        Assert.Equal("seed", settings.Actor.Display);
        // Neither is looked up as a person: a sentinel id resolves to nobody, and asking would say otherwise.
        await _people.DidNotReceive().FindByIdsAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(OperatorAuditEntry.SystemActor.Value) || ids.Contains(Guid.Empty)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnOperatorIsShownByEmail_AndTheEntrySaysWhichStudioAndSearchTerm()
    {
        var actor = PlatformActorId.From(Guid.NewGuid());
        _audit.Entries.Add(OperatorAuditEntry.RecordSearch(actor, OperatorAuditActions.UsersLookup, "+380671234512", null, DateTimeOffset.UtcNow));
        _people.FindByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new PersonAccount(actor.Value, AccountKeyShape.Email, "olena@example.com", null, true, true)]);

        var page = (await Client().ListAsync(Operator, new OperatorAuditFilter(), 0, null, CancellationToken.None)).Value!;

        var search = Assert.Single(page.Items, e => e.Action == OperatorAuditActions.UsersLookup);
        Assert.Equal("olena@example.com", search.Actor.Display);
        // The trail stores the term masked; the page can show no more than the trail holds.
        Assert.DoesNotContain("1234512", search.SearchTerm);
    }

    [Fact]
    public async Task AFailedNameLookup_DegradesTheRows_NotThePage()
    {
        _audit.Entries.Add(Entry());
        _people.FindByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<PersonAccount>>(_ => throw new InvalidOperationException("identity store down"));
        _tenants.FindAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>(), Arg.Any<CancellationToken>())
            .Returns<FlowOS.Modules.Platform.Domain.Tenants.Tenant?>(_ => throw new InvalidOperationException("tenant store down"));

        var result = await Client().ListAsync(Operator, new OperatorAuditFilter(), 0, null, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.NotEmpty(result.Value!.Items);
        Assert.All(result.Value.Items, e => Assert.Null(e.StudioName));
        Assert.All(result.Value.Items.Where(e => e.Actor.Kind == AuditActorKind.Operator), e => Assert.Null(e.Actor.Display));
    }

    private OperatorAuditAdminClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IOperatorAuditRepository>(_audit);
        services.AddSingleton(_people);
        services.AddSingleton(_tenants);
        services.AddScoped<ListOperatorAuditEntriesHandler>();
        return new OperatorAuditAdminClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<OperatorAuditAdminClient>.Instance);
    }

    private static OperatorAuditEntry Entry(DateTimeOffset? at = null) => OperatorAuditEntry.RecordChange(
        PlatformActorId.From(Guid.NewGuid()), OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio,
        Guid.NewGuid(), Guid.NewGuid(), "reason", null, at ?? DateTimeOffset.UtcNow);

    private sealed class FakeAuditRepository : IOperatorAuditRepository
    {
        public List<OperatorAuditEntry> Entries { get; } = [];
        public bool FailOnSave { get; set; }
        public bool ThrowOnList { get; set; }
        public int ListCalls { get; private set; }

        public void Add(OperatorAuditEntry entry) => Entries.Add(entry);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            if (FailOnSave)
            {
                // The view entry was staged before the failed save; a real unit of work would discard it.
                Entries.RemoveAll(e => e.Action == OperatorAuditActions.AuditView);
                throw new InvalidOperationException("audit insert failed");
            }

            return Task.CompletedTask;
        }

        public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
            OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken)
        {
            ListCalls++;
            if (ThrowOnList)
                throw new InvalidOperationException("read failed");

            return Task.FromResult<IReadOnlyList<OperatorAuditEntry>>(
                [.. Entries.Where(e => filter.ToUtc is not { } to || e.OccurredAtUtc < to)
                    .OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Id).Skip(skip).Take(take)]);
        }

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
            => Task.FromResult(0);
    }
}
