// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Audit;
using FlowOS.Modules.Platform.Infrastructure.Conversion;
using FlowOS.Modules.Platform.Infrastructure.Feedback;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Privacy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

// #11449 layer 7 against a real database: the lists of the platform console read in an order the operator can name. Where rows tie, the loop that seeds
// them runs until the database's order of a key differs from its order of ids, so a read that falls back to the id (or to no order) cannot pass by luck.
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class PlatformListOrderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private string _connectionString = "";
    private int _accounts;

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_list_order_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, PlatformDatabaseTemplate.Key, PlatformDatabaseTemplate.MigrateAsync);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(new DbContextOptionsBuilder<PlatformDbContext>()
        .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
        .AddInterceptors(_interceptor)
        .Options);

    private async Task<Guid> SeedAccountAsync(TenantId studio, string? sharedPhone = null)
    {
        await using var db = Db();
        var role = await db.Roles.SingleOrDefaultAsync(r => r.Name == FlowOSRoles.Host);
        if (role is null)
        {
            role = new FlowOSRole(FlowOSRoles.Host) { NormalizedName = FlowOSRoles.Host.ToUpperInvariant() };
            db.Roles.Add(role);
        }

        var n = Interlocked.Increment(ref _accounts);
        // A group of one number is seeded with its keys DESCENDING, so the heap's own order (the order of insertion) is the reverse of the order the reader must give.
        var keyNumber = sharedPhone is null ? n : 999 - n;
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create($"+38067{keyNumber:D3}9999"), studio, $"owner{n}@example.com");
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        if (sharedPhone is not null)
            user.PhoneNumber = sharedPhone;
        db.Users.Add(user);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        return user.Id;
    }

    // Adds accounts of one studio until the database's first `cap` by id are not its first `cap` by account key — then the key order is a fact of the read, not of the ids.
    private async Task SeedUntilTheKeyOrderDiffersFromTheIdOrderAsync(TenantId studio, int cap, string? sharedPhone = null)
    {
        for (var i = 0; i < cap + 2; i++)
            await SeedAccountAsync(studio, sharedPhone);

        for (var attempt = 0; attempt < 40; attempt++)
        {
            await using var db = Db();
            var byId = await db.Users.Where(u => u.TenantId == studio).OrderBy(u => u.Id).Take(cap).Select(u => u.Id).ToListAsync();
            var byKey = await db.Users.Where(u => u.TenantId == studio).OrderBy(u => u.NormalizedUserName).Take(cap).Select(u => u.Id).ToListAsync();
            if (!byId.SequenceEqual(byKey))
                return;

            await SeedAccountAsync(studio, sharedPhone);
        }

        throw new InvalidOperationException("The seeded accounts never separated the key order from the id order.");
    }

    [Fact]
    public async Task TheUserLookup_CutsAWideMatchByAccountKey_NotByGuid()
    {
        var studio = TenantId.New();
        await SeedUntilTheKeyOrderDiffersFromTheIdOrderAsync(studio, cap: 3);

        await using var db = Db();
        var byKey = await db.Users.Where(u => u.TenantId == studio).OrderBy(u => u.NormalizedUserName).Take(3).Select(u => u.Id).ToListAsync();
        var found = await new PersonAccountReader(db).FindAsync("9999", 3, CancellationToken.None);

        Assert.True(found.TotalMatches >= 5);
        Assert.Equal(byKey, found.Accounts.Select(a => a.AccountId));
    }

    [Fact]
    public async Task TheOwnersOfAStudio_ReadByAccountKey_NotByGuid()
    {
        var studio = TenantId.New();
        await using (var db = Db())
        {
            db.Tenants.Add(Tenant.Create(studio, "Order", $"order-{Guid.NewGuid():N}"));
            await db.SaveChangesAsync();
        }

        await SeedUntilTheKeyOrderDiffersFromTheIdOrderAsync(studio, cap: 3);

        await using var read = Db();
        var byKey = await read.Users.Where(u => u.TenantId == studio).OrderBy(u => u.NormalizedUserName).Take(3).Select(u => u.Id).ToListAsync();
        var owners = await new PlatformAdminStudioRepository(read).ListOwnersAsync(studio.Value, 3, CancellationToken.None);

        Assert.Equal(byKey, owners.Items.Select(o => o.AccountId));
    }

    [Fact]
    public async Task TheAccountsOfOneNumber_ReadByAccountKeyInsideTheirGroup()
    {
        var studio = TenantId.New();
        await SeedUntilTheKeyOrderDiffersFromTheIdOrderAsync(studio, cap: 3, sharedPhone: "+380671110000");

        await using var db = Db();
        var byKey = await db.Users.Where(u => u.TenantId == studio).OrderBy(u => u.NormalizedUserName).Select(u => u.Id).ToListAsync();
        var groups = await new PersonAccountReader(db).ListDuplicatePhonesAsync(CancellationToken.None);

        var group = Assert.Single(groups);
        Assert.Equal(byKey, group.Accounts.Select(a => a.AccountId));
    }

    [Fact]
    public async Task ThePrivacyQueue_OverTheLimit_KeepsTheOpenOnesAndTheNewestResolved()
    {
        var now = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        PrivacyRequest Open(int daysAgo) => PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, now.AddDays(-daysAgo));
        PrivacyRequest Closed(int requestedDaysAgo, int resolvedDaysAgo)
        {
            var request = PrivacyRequest.Request(PlatformActorId.New(), PrivacyRequestType.DataExport, now.AddDays(-requestedDaysAgo));
            request.Reject("operator", "not needed", now.AddDays(-resolvedDaysAgo));
            return request;
        }

        var openOld = Open(10);
        var openNew = Open(9);
        var closedOldRequest = Closed(requestedDaysAgo: 30, resolvedDaysAgo: 3);
        var closedMid = Closed(requestedDaysAgo: 20, resolvedDaysAgo: 2);
        var closedNewRequest = Closed(requestedDaysAgo: 1, resolvedDaysAgo: 0);
        await using (var write = Db())
        {
            foreach (var request in new[] { openOld, openNew, closedOldRequest, closedMid, closedNewRequest })
            {
                request.ClearDomainEvents();
                write.PrivacyRequests.Add(request);
            }

            await write.SaveChangesAsync();
        }

        await using var read = Db();
        var queue = await new PrivacyRequestRepository(read).GetQueueAsync(now.AddDays(-30), 3, CancellationToken.None);

        // The cut is by each half's own order: both open rows (oldest request first), then the closed row that was resolved last — the one asked about
        // as «did I already do this one?» — and not the closed row that was REQUESTED first.
        Assert.Equal([openOld.Id.Value, openNew.Id.Value, closedNewRequest.Id.Value], queue.Select(q => q.Id));
    }

    [Fact]
    public async Task TheStuckOutboxMessages_OfOneTypeAtTheMaximum_ReadByTimeThenId()
    {
        var t0 = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        var messages = new[] { t0.AddMinutes(1), t0, t0, t0.AddMinutes(2) }.Select(at =>
        {
            var message = OutboxMessage.For(null, "order.stuck.type", "{}", at);
            for (var i = 0; i < OutboxDrainer.MaxAttempts; i++)
                message.MarkFailed($"attempt {i + 1}");
            return message;
        }).OrderByDescending(m => m.Id.ToString(), StringComparer.Ordinal).ToList();
        foreach (var message in messages)
        {
            await using var write = Db();
            write.Set<OutboxMessage>().Add(message);
            await write.SaveChangesAsync();
        }

        await using var db = Db();
        var byTheDatabase = await db.Set<OutboxMessage>().Where(m => m.EventType == "order.stuck.type")
            .OrderBy(m => m.OccurredAtUtc).ThenBy(m => m.Id).Select(m => m.Id).ToListAsync();
        var stuck = await new OutboxAdminRepository(db, new OutboxRequeueSafetyRegistry([])).ListStuckAsync(CancellationToken.None);

        Assert.Equal(byTheDatabase, stuck.Where(s => s.EventType == "order.stuck.type").Select(s => s.Id));
    }

    // The queues are CUT at `limit`: rows of one instant that tie on the key must tie the same way every read, or the cut moves which of them the operator sees.
    // The heap keeps the order of insertion, so rows go in against the direction of the tie-break being tested: an unordered read then answers the wrong way round.
    private async Task SaveOneByOneAgainstTheTieBreakAsync<T>(IEnumerable<T> rows, Func<T, Guid> id, Action<PlatformDbContext, T> add, bool tieBreakIsAscending = true)
    {
        var ordered = tieBreakIsAscending
            ? rows.OrderByDescending(r => id(r).ToString(), StringComparer.Ordinal)
            : rows.OrderBy(r => id(r).ToString(), StringComparer.Ordinal);
        foreach (var row in ordered)
        {
            await using var write = Db();
            add(write, row);
            await write.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task TheOpenFeedback_OfOneInstant_IsCutByTheId()
    {
        var at = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        var rows = Enumerable.Range(0, 4).Select(i => FeedbackSubmission.Capture($"Margaret {i}", "you@example.com", $"Something is broken {i}", null, at, null)).ToList();
        await SaveOneByOneAgainstTheTieBreakAsync(rows, r => r.Id.Value, (db, r) => db.FeedbackSubmissions.Add(r));

        await using var read = Db();
        var firstTwoByTheDatabase = await read.FeedbackSubmissions.OrderBy(f => f.SubmittedAtUtc).ThenBy(f => f.Id).Take(2).Select(f => f.Id).ToListAsync();
        var found = await new FeedbackSubmissionRepository(read).GetOpenAsync(2, CancellationToken.None);

        Assert.Equal(firstTwoByTheDatabase, found.Select(f => f.Id));
    }

    [Fact]
    public async Task TheUnansweredLeads_OfOneInstant_AreCutByTheId()
    {
        var at = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        var rows = Enumerable.Range(0, 4).Select(i => ConversionLead.CaptureRequest(ConversionLeadRole.Owner, "Студія", $"+380 67 000 00 0{i}", "Київ", null, at)).ToList();
        await SaveOneByOneAgainstTheTieBreakAsync(rows, r => r.Id.Value, (db, r) => db.ConversionLeads.Add(r));

        await using var read = Db();
        var firstTwoByTheDatabase = await read.ConversionLeads.Where(l => l.Status == ConversionLeadStatus.Unanswered)
            .OrderBy(l => l.SubmittedAtUtc).ThenBy(l => l.Id).Take(2).Select(l => l.Id).ToListAsync();
        var found = await new ConversionLeadRepository(read).GetByStatusAsync(ConversionLeadStatus.Unanswered, 2, CancellationToken.None);

        Assert.Equal(firstTwoByTheDatabase, found.Select(l => l.Id));
    }

    [Fact]
    public async Task TheExportPackages_OfOneInstant_AreCutByTheId()
    {
        var at = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        var rows = Enumerable.Range(0, 4).Select(_ => DataExportPackage.Begin(PlatformActorId.New(), PrivacyRequestId.New(), at)).ToList();
        await SaveOneByOneAgainstTheTieBreakAsync(rows, r => r.Id.Value, (db, r) => db.DataExportPackages.Add(r), tieBreakIsAscending: false);

        await using var read = Db();
        var firstTwoByTheDatabase = await read.DataExportPackages.OrderByDescending(p => p.RequestedAtUtc).ThenByDescending(p => p.Id).Take(2).Select(p => p.Id.Value).ToListAsync();
        var found = await new DataExportPackageOperatorReader(read).GetAsync(at.AddDays(-30), 2, CancellationToken.None);

        Assert.Equal(firstTwoByTheDatabase, found.Select(r => r.PackageId));
    }

    [Fact]
    public async Task TheStatusHistoryOfAStudio_OfOneInstant_IsCutByTheIdNewestFirst()
    {
        var studio = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        var rows = Enumerable.Range(0, 4).Select(i => OperatorAuditEntry.RecordChange(
            PlatformActorId.New(), OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio, studio, studio, $"reason {i}", null, at)).ToList();
        await SaveOneByOneAgainstTheTieBreakAsync(rows, r => r.Id, (db, r) => db.Set<OperatorAuditEntry>().Add(r), tieBreakIsAscending: false);

        await using var read = Db();
        var firstTwoByTheDatabase = await read.Set<OperatorAuditEntry>().Where(e => e.SubjectStudioId == studio)
            .OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Id).Take(2).Select(e => e.OccurredAtUtc).ToListAsync();
        var reasons = await read.Set<OperatorAuditEntry>().Where(e => e.SubjectStudioId == studio)
            .OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Id).Take(2).Select(e => e.Reason).ToListAsync();
        var found = await new PlatformAdminStudioRepository(read).ListStatusChangesAsync(studio, 2, CancellationToken.None);

        Assert.Equal(firstTwoByTheDatabase.Count, found.Count);
        Assert.Equal(reasons, found.Select(f => f.Reason));
    }

    [Fact]
    public async Task TheMembersOfASpace_JoinedAtOneInstant_ReadTheIdAfterTheInvitation()
    {
        var space = TenantId.New();
        var inviter = PlatformActorId.New();
        var at = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        var rows = Enumerable.Range(0, 4).Select(_ => SpaceMember.InviteAdministrator(space, PlatformActorId.New(), inviter, at)).ToList();
        await SaveOneByOneAgainstTheTieBreakAsync(rows, r => r.Id, (db, r) => db.SpaceMembers.Add(r));

        await using var read = Db();
        var byTheDatabase = await read.SpaceMembers.Where(m => m.TenantId == space).OrderBy(m => m.CreatedAtUtc).ThenBy(m => m.Id).Select(m => m.Id).ToListAsync();
        var found = await new SpaceAccessStore(read).ListMembersAsync(space, CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(m => m.Id));
    }

    [Fact]
    public async Task TheAuditLog_OfOneInstant_IsCutByTheIdNewestFirst()
    {
        var studio = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);
        var rows = Enumerable.Range(0, 4).Select(i => OperatorAuditEntry.RecordChange(
            PlatformActorId.New(), OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio, studio, studio, $"reason {i}", null, at)).ToList();
        await SaveOneByOneAgainstTheTieBreakAsync(rows, r => r.Id, (db, r) => db.Set<OperatorAuditEntry>().Add(r), tieBreakIsAscending: false);

        await using var read = Db();
        var firstTwoByTheDatabase = await read.Set<OperatorAuditEntry>().Where(e => e.SubjectStudioId == studio)
            .OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Id).Take(2).Select(e => e.Id).ToListAsync();
        var found = await new OperatorAuditRepository(read).ListAsync(new OperatorAuditFilter(StudioId: studio), 0, 2, CancellationToken.None);

        Assert.Equal(firstTwoByTheDatabase, found.Select(e => e.Id));
    }

    [Fact]
    public void TheSubscribersOfAnEvent_AreListedByName_NotInTheOrderTheyWereRegistered()
    {
        var registry = new OutboxRequeueSafetyRegistry([new ZetaHandler(), new AlphaHandler()]);

        Assert.Equal([nameof(AlphaHandler), nameof(ZetaHandler)], registry.SubscribersFor("order.subscribers"));
    }

    private sealed class ZetaHandler : IOutboxEventHandler
    {
        public string EventType => "order.subscribers";

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class AlphaHandler : IOutboxEventHandler
    {
        public string EventType => "order.subscribers";

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
