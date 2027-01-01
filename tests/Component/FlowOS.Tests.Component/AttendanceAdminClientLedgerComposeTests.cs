// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Trust;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using AttSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using PractitionerTrustActType = FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustActType;

namespace FlowOS.Tests.Component;

// #8662 — the host's «Завершити» seals the class and then composes the edges it raised into the trust ledger. An edge is
// recorded as composed only once the ledger took it; marked in the seal's own save, it was lost for good when the append
// failed, because ActOccurrence.PendingLedgerEdges never offers a composed edge again. The REAL AttendanceAdminClient,
// handlers and composer; only the repositories and the weight config are doubles.
public sealed class AttendanceAdminClientLedgerComposeTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset ExpectedEnd = new(2026, 10, 26, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ASealWhoseLedgerAppendIsRefused_LeavesTheEdgesPendingForTheNextSettlement()
    {
        var h = new Harness(appendFailsWith: new InvalidOperationException("trust.ledger_erased"));

        var result = await h.SealAsync();

        Assert.Equal(SealOccurrenceResultKind.Sealed, result.Kind);
        Assert.Equal(OccurrenceStatus.Sealed, h.Occurrence.Status);
        Assert.Empty(h.Occurrence.ComposedLedgerEdges);
        Assert.NotEmpty(h.Occurrence.PendingLedgerEdges(Harness.Assembled));
    }

    [Fact]
    public async Task ASealWhoseLedgerAppendThrowsAnInfrastructureError_LeavesTheEdgesPending_AndTheSealStands()
    {
        var h = new Harness(appendFailsWith: new IOException("connection reset"));

        await Assert.ThrowsAsync<IOException>(() => h.SealAsync());

        Assert.Equal(OccurrenceStatus.Sealed, h.Occurrence.Status);
        Assert.Empty(h.Occurrence.ComposedLedgerEdges);
        Assert.NotEmpty(h.Occurrence.PendingLedgerEdges(Harness.Assembled));
    }

    [Fact]
    public async Task ASealWhoseEdgesTheLedgerTook_MarksThemComposed_AndTheRoster_ReopenOffersNothing()
    {
        var h = new Harness(appendFailsWith: null);

        var result = await h.SealAsync();

        Assert.Equal(SealOccurrenceResultKind.Sealed, result.Kind);
        Assert.NotEmpty(h.Occurrence.ComposedLedgerEdges);
        Assert.Empty(h.Occurrence.PendingLedgerEdges(Harness.Assembled));
        Assert.Equal(h.Occurrence.ComposedLedgerEdges.Count, h.AppendedEntries);
    }

    [Fact]
    public async Task AnEdgeTheWeightConfigWithholds_IsMarkedComposed_BecauseTheWithholdIsNeverRetried()
    {
        var h = new Harness(appendFailsWith: null, weightConfigured: false);

        var result = await h.SealAsync();

        Assert.Equal(SealOccurrenceResultKind.Sealed, result.Kind);
        Assert.NotEmpty(h.Occurrence.ComposedLedgerEdges);
        Assert.Empty(h.Occurrence.PendingLedgerEdges(Harness.Assembled));
        Assert.Equal(0, h.AppendedEntries);
    }

    [Fact]
    public async Task AMarkThatFailsWhileALaterAppendHasFailed_DoesNotReplaceTheAppendFailure()
    {
        var h = new Harness(appendFailsWith: new IOException("connection reset"), withStudent: true, failAppendFromCall: 2, markFails: true);

        var failure = await Assert.ThrowsAsync<IOException>(() => h.SealAsync());

        Assert.Equal("connection reset", failure.Message);
        Assert.Equal(1, h.AppendedEntries);
    }

    [Fact]
    public async Task AnAppendThatLandedBeforeALaterAppendFailed_IsStillMarkedComposed()
    {
        var h = new Harness(appendFailsWith: new IOException("connection reset"), withStudent: true, failAppendFromCall: 2);

        await Assert.ThrowsAsync<IOException>(() => h.SealAsync());

        Assert.Equal(1, h.AppendedEntries);
        Assert.Single(h.Occurrence.ComposedLedgerEdges);
        Assert.NotEmpty(h.Occurrence.PendingLedgerEdges(Harness.Assembled));
    }

    private sealed class Harness
    {
        public static readonly IPresenceProof Assembled = new AssembledStub();

        private readonly AttendanceAdminClient _client;
        private readonly PlatformActorId _host = PlatformActorId.New();

        public Harness(Exception? appendFailsWith, bool weightConfigured = true, bool withStudent = false, int failAppendFromCall = 1, bool markFails = false)
        {
            var host = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef.From(_host);
            Occurrence = ActOccurrence.Open(Tenant, AttSlotId.New(), host, ExpectedEnd);
            Occurrence.RecordTeacherPresent(FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef.From(PlatformActorId.New()), host);
            if (withStudent)
                Occurrence.RecordStudentPresent(FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef.From(PlatformActorId.New()), host, CommitKind.Booked);

            var occurrences = Substitute.For<IActOccurrenceRepository>();
            occurrences.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => ci.Arg<ActOccurrenceId>() == Occurrence.Id ? Occurrence : null);
            occurrences.FindBySlotAsync(Arg.Any<AttSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => ci.Arg<AttSlotId>() == Occurrence.SlotId ? Occurrence : null);
            var occurrenceSaves = 0;
            occurrences.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
                ++occurrenceSaves > 1 && markFails ? Task.FromException(new InvalidOperationException("mark-failed")) : Task.CompletedTask);

            var hostResolver = Substitute.For<ITenantHostResolver>();
            hostResolver.IsHostOfTenantAsync(Tenant, _host, Arg.Any<CancellationToken>()).Returns(true);

            var ledgers = Substitute.For<ITrustLedgerRepository>();
            ledgers.FindByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(ci => TrustLedger.Open(ci.Arg<PlatformActorId>()));
            var ledgerSaves = 0;
            ledgers.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
            {
                if (appendFailsWith is not null && ++ledgerSaves >= failAppendFromCall)
                    return Task.FromException(appendFailsWith);
                AppendedEntries++;
                return Task.CompletedTask;
            });

            var weights = Substitute.For<ITrustWeightConfig>();
            weights.TryResolveBaseDelta(Arg.Any<WeightConfigVersion>(), Arg.Any<PractitionerTrustActType>(), out Arg.Any<TrustDelta>())
                .Returns(ci =>
                {
                    ci[2] = new TrustDelta(1m);
                    return weightConfigured;
                });

            var services = new ServiceCollection()
                .AddSingleton(occurrences)
                .AddSingleton(hostResolver)
                // With no teacher named the client reads the slot, to tell a practitioner's class in the hall from the hall's own (#14063).
                .AddSingleton(Substitute.For<IScheduleSlotRepository>())
                .AddSingleton(ledgers)
                .AddSingleton(weights)
                .AddSingleton(Assembled)
                .AddSingleton(Substitute.For<ISealedVisitConsumptionPort>())
                .AddSingleton(Substitute.For<IClassClosedNotificationPort>())
                .AddScoped<FindOccurrenceBySlotQueryHandler>()
                .AddScoped<GetActOccurrenceQueryHandler>()
                .AddScoped<SealActOccurrenceHandler>()
                .AddScoped<MarkLedgerEdgesComposedHandler>()
                .AddScoped<GetTrustLedgerHandler>()
                .AddScoped<OpenTrustLedgerHandler>()
                .AddScoped<AppendActEntryHandler>()
                .BuildServiceProvider();

            _client = new AttendanceAdminClient(
                services.GetRequiredService<IServiceScopeFactory>(),
                Substitute.For<FlowOS.Web.Booking.IBookingAdminClient>(),
                Substitute.For<FlowOS.Web.CRM.ICrmAdminClient>(),
                NullLogger<AttendanceAdminClient>.Instance);
        }

        public ActOccurrence Occurrence { get; }

        public int AppendedEntries { get; private set; }

        public Task<SealOccurrenceResult> SealAsync()
            => _client.SealOccurrenceForSlotAsync(Tenant.Value, Occurrence.SlotId.Value, _host.Value, CancellationToken.None);
    }

    private sealed class AssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
