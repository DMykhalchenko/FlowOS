// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using AttSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// DEC-390 (#9161) — who may correct a SEALED roster, through the REAL AttendanceAdminClient: the conductor, and a host of the studio
// (the owner's own answer). The aggregate enforces the conductor half; the studio-owner half is an Identity fact it cannot see, so the
// client answers it and passes it in — and this is the only place that is checked.
public sealed class AttendanceAdminClientSealedRosterCorrectionTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset ClassEnd = new(2026, 7, 20, 19, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TheConductor_RemovesAMistakenWalkIn_FromASealedClass()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var (occ, walkIn) = h.SealedClass(host, teacher);

        var result = await h.Client.RemoveWalkInAfterSealAsync(Tenant.Value, occ.Id.Value, walkIn.Value, teacher.Value, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(occ.Parts, p => p.Subject == TrustSubjectRef.From(walkIn));
    }

    [Fact]
    public async Task AHostOfTheStudio_WhoIsNotTheConductor_MayCorrect_TheOwnerPath()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var (occ, walkIn) = h.SealedClass(host, teacher);

        var result = await h.Client.RemoveWalkInAfterSealAsync(Tenant.Value, occ.Id.Value, walkIn.Value, host.Value, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(occ.Parts, p => p.Subject == TrustSubjectRef.From(walkIn));
    }

    // #14053 (DEC-458) — a renter's sealed class is theirs: the hall's Host corrects nothing in it (D50-E6).
    [Fact]
    public async Task TheHallsHost_CannotCorrect_ARentersSealedClass()
    {
        var host = PlatformActorId.New();
        var renter = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        h.RentTheHallTo(renter);
        var (occ, walkIn) = h.SealedClass(host, renter);

        var result = await h.Client.RemoveWalkInAfterSealAsync(Tenant.Value, occ.Id.Value, walkIn.Value, host.Value, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        Assert.Contains(occ.Parts, p => p.Subject == TrustSubjectRef.From(walkIn));
    }

    [Fact]
    public async Task SomeoneWhoIsNeitherConductorNorHost_IsRefused_AndNothingChanges()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var (occ, walkIn) = h.SealedClass(host, teacher);

        var removed = await h.Client.RemoveWalkInAfterSealAsync(Tenant.Value, occ.Id.Value, walkIn.Value, PlatformActorId.New().Value, CancellationToken.None);
        var added = await h.Client.AddWalkInAfterSealAsync(Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, PlatformActorId.New().Value, CancellationToken.None);
        var flipped = await h.Client.CorrectPresenceAfterSealAsync(Tenant.Value, occ.Id.Value, walkIn.Value, present: false, PlatformActorId.New().Value, CancellationToken.None);

        Assert.All(new[] { removed, added, flipped }, r => Assert.Equal("act.not_conductor", r.ErrorCode));
        Assert.Contains(occ.Parts, p => p.Subject == TrustSubjectRef.From(walkIn));
    }

    [Fact]
    public async Task AddingAPerson_ToASealedClass_Succeeds_ForTheConductor()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var (occ, _) = h.SealedClass(host, teacher);
        var missed = PlatformActorId.New();

        var result = await h.Client.AddWalkInAfterSealAsync(Tenant.Value, occ.Id.Value, missed.Value, teacher.Value, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(occ.Parts, p => p.Subject == TrustSubjectRef.From(missed) && p.Fulfilment == PartFulfilment.Present);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Harness
    {
        private readonly List<ActOccurrence> _store = [];
        private SlotOwner? _owner;

        // A class a practitioner holds in the studio's hall carries the studio's tenant and the practitioner as owner.
        public void RentTheHallTo(PlatformActorId renter) => _owner = SlotOwner.Practitioner(renter);

        private ScheduleSlot Slot() => ScheduleSlot.CreateHistoricalFixture(
            Tenant, "Hatha", new TimeRange(ClassEnd.AddHours(-1), ClassEnd), 10, "Yoga", HallId.New(), priceKopecks: 25000, ownedBy: _owner);

        public AttendanceAdminClient Client { get; }

        public Harness(IReadOnlyList<PlatformActorId> hosts)
        {
            var repository = Substitute.For<IActOccurrenceRepository>();
            repository.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => _store.FirstOrDefault(o => o.Id == ci.Arg<ActOccurrenceId>() && o.TenantId == ci.Arg<TenantId>()));
            repository.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

            var hostResolver = Substitute.For<ITenantHostResolver>();
            hostResolver.IsHostOfTenantAsync(Tenant, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(ci => hosts.Contains(ci.Arg<PlatformActorId>()));

            var proof = Substitute.For<IPresenceProof>();
            proof.TryAssemble(Arg.Any<ActOccurrence>()).Returns(new PresenceProofResult.Assembled());

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(_ => Slot());

            var services = new ServiceCollection()
                .AddSingleton(slots)
                .AddSingleton<TimeProvider>(new FixedClock(ClassEnd.AddHours(1)))
                .AddSingleton(repository)
                .AddSingleton(hostResolver)
                .AddSingleton(proof)
                .AddSingleton(Substitute.For<ISealedVisitConsumptionPort>())
                .AddSingleton(Substitute.For<IRosterCorrectionNotificationPort>())
                .AddScoped<GetActOccurrenceQueryHandler>()
                .AddScoped<RemoveWalkInAfterSealHandler>()
                .AddScoped<AddWalkInAfterSealHandler>()
                .AddScoped<CorrectPresenceAfterSealHandler>()
                .BuildServiceProvider();

            Client = new AttendanceAdminClient(
                services.GetRequiredService<IServiceScopeFactory>(),
                Substitute.For<IBookingAdminClient>(),
                Substitute.For<ICrmAdminClient>(),
                NullLogger<AttendanceAdminClient>.Instance);
        }

        public (ActOccurrence Occurrence, PlatformActorId WalkIn) SealedClass(PlatformActorId host, PlatformActorId teacher)
        {
            var occ = ActOccurrence.Open(Tenant, AttSlotId.New(), TrustSubjectRef.From(host), ClassEnd, conductor: TrustSubjectRef.From(teacher));
            occ.RecordTeacherPresent(TrustSubjectRef.From(teacher), TrustSubjectRef.From(teacher));
            var walkIn = PlatformActorId.New();
            occ.RecordStudentPresent(TrustSubjectRef.From(walkIn), TrustSubjectRef.From(teacher), CommitKind.WalkIn);
            occ.Seal(TrustSubjectRef.From(teacher), Substitute.For<IPresenceProof>());
            occ.ClearDomainEvents();
            _store.Add(occ);
            return (occ, walkIn);
        }
    }
}
