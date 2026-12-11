// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Attendance.Domain;

// #8662 — against a real server: the host's seal commits WITHOUT any composed edge, the edges are pending until the
// composing layer marks them, and the mark is stored once however many times it is sent. The ledger append that sits between
// the two steps is covered by AttendanceAdminClientLedgerComposeTests; what only Postgres can say is that the mark persists
// through the owned collection and the row version.
[Trait("Category", "RequiresContainer")]
[Collection(AttendancePostgresCollection.Name)]
public sealed class LedgerEdgesComposedPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset ExpectedEnd = new(2026, 10, 26, 18, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"attendance_composed_edges_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new AttendanceDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<AttendanceDbContext> Options() =>
        new DbContextOptionsBuilder<AttendanceDbContext>().UseNpgsql(_connectionString).Options;

    private static TrustSubjectRef Person() => TrustSubjectRef.From(PlatformActorId.New());

    [Fact]
    public async Task ASealCommitsWithNoComposedEdge_AndTheMarkIsStoredOnceHoweverOftenItIsSent()
    {
        var tenant = TenantId.New();
        var host = Person();
        var opened = ActOccurrence.Open(tenant, SlotId.New(), host, ExpectedEnd);
        opened.RecordTeacherPresent(Person(), host);
        await using (var seed = new AttendanceDbContext(Options()))
        {
            seed.ActOccurrences.Add(opened);
            await seed.SaveChangesAsync();
        }

        IReadOnlyList<FlowOS.Modules.Attendance.Domain.Events.TrustEdgeEligibilityRaised> raised;
        await using (var ctx = new AttendanceDbContext(Options()))
        {
            var sealer = new SealActOccurrenceHandler(
                new ActOccurrenceRepository(ctx), new AssembledProof(),
                new NoConsumption(), new NoNotification());
            raised = (await sealer.HandleAsync(new SealActOccurrenceCommand(tenant, opened.Id, host), CancellationToken.None)).RaisedEligibilities;
        }

        Assert.NotEmpty(raised);
        Assert.Empty((await ReloadAsync(tenant, opened.Id)).ComposedLedgerEdges);
        Assert.NotEmpty((await ReloadAsync(tenant, opened.Id)).PendingLedgerEdges(new AssembledProof()));

        for (var send = 0; send < 2; send++)
        {
            await using var ctx = new AttendanceDbContext(Options());
            await new MarkLedgerEdgesComposedHandler(new ActOccurrenceRepository(ctx))
                .HandleAsync(new MarkLedgerEdgesComposedCommand(tenant, opened.Id, raised), CancellationToken.None);
        }

        var stored = await ReloadAsync(tenant, opened.Id);
        Assert.Equal(raised.Count, stored.ComposedLedgerEdges.Count);
        Assert.Empty(stored.PendingLedgerEdges(new AssembledProof()));
    }

    private async Task<ActOccurrence> ReloadAsync(TenantId tenant, ActOccurrenceId id)
    {
        await using var ctx = new AttendanceDbContext(Options());
        return (await new ActOccurrenceRepository(ctx).FindAsync(id, tenant, CancellationToken.None))!;
    }

    private sealed class NoConsumption : ISealedVisitConsumptionPort
    {
        public Task<IReadOnlyList<FailedVisitDraw>> ConsumeAsync(TenantId? tenantId, Guid slotId, DateTimeOffset classEndedAt, IReadOnlyList<SealedPresence> present, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FailedVisitDraw>>([]);
    }

    private sealed class NoNotification : IClassClosedNotificationPort
    {
        public Task NotifyClosedAsync(TenantId? tenantId, Guid occurrenceId, Guid slotId, IReadOnlyList<Guid> participantActorIds, IReadOnlyList<Guid> presentActorIds, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class AssembledProof : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
