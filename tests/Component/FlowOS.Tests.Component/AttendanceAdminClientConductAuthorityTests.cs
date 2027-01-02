// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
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

// DEC-147 (#6362) — "enforced server-side, not only by hiding the key": the REAL AttendanceAdminClient, which
// is what every conduct key calls. A stranger is also refused by the aggregate itself
// (ActOccurrenceConductorTests); who is a Host of the studio — ANY of whom conducts any of its classes (DEC-458,
// #14053) — is an Identity fact the aggregate cannot see, and this client is the only place it is checked.
public sealed class AttendanceAdminClientConductAuthorityTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task TheHost_AddsAWalkIn_ToAClassTheTeacherConducts()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: teacher);

        var result = await h.Client.AddWalkInAsync(Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, host.Value, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(occ.Parts, p => p.Role == ActRole.Student);
    }

    // #14053 (DEC-458) — the hall's Host is no Host of a class a practitioner holds in that hall: the students are the practitioner's (D50-E6).
    [Fact]
    public async Task TheHallsHost_HasNoSayInARentersClass_AndTheRenterHasIt()
    {
        var host = PlatformActorId.New();
        var renter = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        h.RentTheHallTo(renter);
        var occ = h.Occurrence(host, conductor: renter);

        var refused = await h.Client.AddWalkInAsync(Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, host.Value, CancellationToken.None);

        Assert.Equal("act.not_conductor", refused.ErrorCode);
        Assert.False(await h.Client.MayConductAsync(Tenant.Value, occ.SlotId.Value, host.Value, CancellationToken.None));
        Assert.False(await h.Client.ActsAsHostAsync(Tenant.Value, occ.SlotId.Value, host.Value, CancellationToken.None));
        Assert.DoesNotContain(occ.Parts, p => p.Role == ActRole.Student);
        Assert.True(await h.Client.MayConductAsync(Tenant.Value, occ.SlotId.Value, renter.Value, CancellationToken.None));
    }

    // #14063 — with no teacher named DEC-147's fallback is not the hall's: the renter conducts their own class.
    [Fact]
    public async Task WithNoTeacherNamed_ARentersClass_IsConductedByTheRenter_AndNotByTheHallsHost()
    {
        var host = PlatformActorId.New();
        var renter = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        h.RentTheHallTo(renter);
        var occ = h.Occurrence(host, conductor: null);

        var refused = await h.Client.AddWalkInAsync(Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, host.Value, CancellationToken.None);

        Assert.Equal("act.not_conductor", refused.ErrorCode);
        Assert.False(await h.Client.MayConductAsync(Tenant.Value, occ.SlotId.Value, host.Value, CancellationToken.None));
        Assert.False(await h.Client.ActsAsHostAsync(Tenant.Value, occ.SlotId.Value, host.Value, CancellationToken.None));
        Assert.True((await h.Client.AddWalkInAsync(Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, renter.Value, CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task SomeoneWhoIsNeitherTeacherNorHost_CannotAddAWalkIn()
    {
        var host = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: PlatformActorId.New());

        var result = await h.Client.AddWalkInAsync(
            Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, PlatformActorId.New().Value, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        Assert.DoesNotContain(occ.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task TheTeacher_AddsAWalkIn_ToTheClassTheyConduct()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: teacher);

        var result = await h.Client.AddWalkInAsync(Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, teacher.Value, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Single(occ.Parts, p => p.Role == ActRole.Student);
    }

    // #6365 — the same conduct gate applies to the anonymous-visitor door, checked BEFORE the CRM write so a
    // refusal never leaves an orphan Client record behind (flagged in review by Tesseract, #6372/#6373).
    [Fact]
    public async Task SomeoneWhoIsNeitherTeacherNorHost_CannotAddAnAnonymousVisitor()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: teacher);

        var result = await h.Client.AddAnonymousVisitorWalkInAsync(Tenant.Value, occ.Id.Value, "Гість 1", PlatformActorId.New().Value, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        Assert.DoesNotContain(occ.Parts, p => p.Role == ActRole.Student);
        await h.CrmClient.DidNotReceive().CreateAnonymousVisitorAsync(Arg.Any<TenantId>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheTeacher_AddsAnAnonymousVisitor_ToTheClassTheyConduct()
    {
        var teacher = PlatformActorId.New();
        var host = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: teacher);
        var visitorClientId = Guid.NewGuid();
        h.CrmClient.CreateAnonymousVisitorAsync(Tenant, "Гість 1", Arg.Any<CancellationToken>())
            .Returns(new ClientDto(visitorClientId, "Гість 1", string.Empty, null, null, "Active", GdprConsentGiven: false, IsErased: false));

        var result = await h.Client.AddAnonymousVisitorWalkInAsync(Tenant.Value, occ.Id.Value, "Гість 1", teacher.Value, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(visitorClientId, result.ClientId);
        Assert.Equal("Гість 1", result.DisplayName);
        var part = Assert.Single(occ.Parts, p => p.Role == ActRole.Student);
        Assert.False(part.Subject!.Value.IsPlatformRooted);
        // #6365 — re-read after the attach, same rule ConductorPhoneAddClient.AttachAsWalkInAsync follows:
        // the part it laid is what phase 3's payment step (EventDetail) keys the order by.
        Assert.Equal(part.Id.Value, result.WalkInPartId);
    }

    // The fallback, both halves. A class with no conductor named is conducted by a Host of the studio — and by
    // nobody else. Before DEC-147 this client checked nothing: only the component's key visibility stood
    // between any signed-in person and this roster.
    [Fact]
    public async Task WithNoConductor_AHostOfTheStudio_Conducts()
    {
        var anchoredHost = PlatformActorId.New();
        var otherHost = PlatformActorId.New();
        var h = new Harness(hosts: [anchoredHost, otherHost]);
        var occ = h.Occurrence(anchoredHost, conductor: null);

        var result = await h.Client.AddWalkInAsync(Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, otherHost.Value, CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task WithNoConductor_SomeoneWhoIsNotAHost_IsRefused()
    {
        var host = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: null);

        var result = await h.Client.AddWalkInAsync(Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, PlatformActorId.New().Value, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        Assert.DoesNotContain(occ.Parts, p => p.Role == ActRole.Student);
    }

    [Fact]
    public async Task TheHost_Closes_AClassTheTeacherConducts()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: teacher);

        var result = await h.Client.SealOccurrenceForSlotAsync(Tenant.Value, occ.SlotId.Value, host.Value, CancellationToken.None);

        Assert.Equal(SealOccurrenceResultKind.Sealed, result.Kind);
        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
    }

    [Fact]
    public async Task MayConduct_AnswersForTheTeacherAndTheHost_AndForNobodyElse()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: teacher);

        Assert.True(await h.Client.MayConductAsync(Tenant.Value, occ.SlotId.Value, teacher.Value, CancellationToken.None));
        Assert.True(await h.Client.MayConductAsync(Tenant.Value, occ.SlotId.Value, host.Value, CancellationToken.None));
        Assert.False(await h.Client.MayConductAsync(Tenant.Value, occ.SlotId.Value, PlatformActorId.New().Value, CancellationToken.None));
    }

    // #7351 (D14-T5) — «Усі прийшли» goes through the same conduct gate as every other mark: the class's teacher or a Host.
    [Fact]
    public async Task TheHost_MarksEveryonePresent_InAClassTheTeacherConducts()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: teacher);
        occ.ExpectPart(ActRole.Student, TrustSubjectRef.From(PlatformActorId.New()));

        var result = await h.Client.MarkAllStudentsPresentAsync(Tenant.Value, occ.Id.Value, host.Value, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(PartFulfilment.Present, Assert.Single(occ.Parts, p => p.Role == ActRole.Student).Fulfilment);
    }

    [Fact]
    public async Task TheTeacher_MarksEveryPendingStudentPresent_AndPressingTwiceMarksNoOne()
    {
        var host = PlatformActorId.New();
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: [host]);
        var occ = h.Occurrence(host, conductor: teacher);
        occ.ExpectPart(ActRole.Student, TrustSubjectRef.From(PlatformActorId.New()));
        occ.ExpectPart(ActRole.Student, TrustSubjectRef.From(PlatformActorId.New()));

        var first = await h.Client.MarkAllStudentsPresentAsync(Tenant.Value, occ.Id.Value, teacher.Value, CancellationToken.None);
        var second = await h.Client.MarkAllStudentsPresentAsync(Tenant.Value, occ.Id.Value, teacher.Value, CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.Equal(2, first.Marked);
        Assert.True(second.IsSuccess);
        Assert.Equal(0, second.Marked);
        Assert.All(occ.Parts.Where(p => p.Role == ActRole.Student), p => Assert.Equal(PartFulfilment.Present, p.Fulfilment));
    }

    // #12719 — a teacher with no studio is the host and the conductor of their own class; there is no studio Host to fall back to.
    [Fact]
    public async Task StudioLess_TheTeacherConducts_MarksAPersonPresent_AndNobodyElseMay()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var stranger = PlatformActorId.New();
        var h = new Harness(hosts: [stranger]);
        var occ = h.Occurrence(teacher, conductor: teacher, studioLess: true);

        Assert.True(await h.Client.MayConductAsync(null, occ.SlotId.Value, teacher.Value, CancellationToken.None));
        Assert.False(await h.Client.MayConductAsync(null, occ.SlotId.Value, stranger.Value, CancellationToken.None));

        var refused = await h.Client.RecordStudentPresentAsync(null, occ.Id.Value, student.Value, stranger.Value, CancellationToken.None);
        var marked = await h.Client.RecordStudentPresentAsync(null, occ.Id.Value, student.Value, teacher.Value, CancellationToken.None);

        Assert.Equal("act.not_conductor", refused.ErrorCode);
        Assert.True(marked.IsSuccess);
        Assert.Single(occ.Parts, p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present);
    }

    [Fact]
    public async Task StudioLess_ATenantCannotMarkOnTheOccurrence()
    {
        var teacher = PlatformActorId.New();
        var h = new Harness(hosts: []);
        var occ = h.Occurrence(teacher, conductor: teacher, studioLess: true);

        var result = await h.Client.RecordStudentPresentAsync(Tenant.Value, occ.Id.Value, PlatformActorId.New().Value, teacher.Value, CancellationToken.None);

        Assert.Equal("act.not_conductor", result.ErrorCode);
        Assert.DoesNotContain(occ.Parts, p => p.Role == ActRole.Student);
    }

    private sealed class Harness
    {
        private readonly List<ActOccurrence> _store = [];
        private ScheduleSlot _slot = Slot(owner: null);

        // A class a practitioner holds in the studio's hall carries the studio's tenant and the practitioner as owner.
        public void RentTheHallTo(PlatformActorId renter) => _slot = Slot(SlotOwner.Practitioner(renter));

        private static ScheduleSlot Slot(SlotOwner? owner)
        {
            var start = new DateTimeOffset(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);
            return ScheduleSlot.CreateHistoricalFixture(
                Tenant, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Yoga", HallId.New(), priceKopecks: 25000, ownedBy: owner);
        }

        public AttendanceAdminClient Client { get; }
        public ICrmAdminClient CrmClient { get; }

        public Harness(IReadOnlyList<PlatformActorId> hosts)
        {
            var repository = Substitute.For<IActOccurrenceRepository>();
            repository.FindAsync(Arg.Any<ActOccurrenceId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
                .Returns(ci => _store.FirstOrDefault(o => o.Id == ci.Arg<ActOccurrenceId>() && o.TenantIdOrNull == ci.Arg<TenantId?>()));
            repository.FindBySlotAsync(Arg.Any<AttSlotId>(), Arg.Any<TenantId?>(), Arg.Any<CancellationToken>())
                .Returns(ci => _store.FirstOrDefault(o => o.SlotId == ci.Arg<AttSlotId>() && o.TenantIdOrNull == ci.Arg<TenantId?>()));
            repository.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

            var hostResolver = Substitute.For<ITenantHostResolver>();
            hostResolver.IsHostOfTenantAsync(Tenant, Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(ci => hosts.Contains(ci.Arg<PlatformActorId>()));

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(_ => _slot);

            var services = new ServiceCollection()
                .AddSingleton(repository)
                .AddSingleton(slots)
                .AddSingleton(hostResolver)
                .AddSingleton(Substitute.For<IPresenceProof>())
                .AddSingleton(Substitute.For<ISealedVisitConsumptionPort>())
                .AddSingleton(Substitute.For<IClassClosedNotificationPort>())
                .AddScoped<FindOccurrenceBySlotQueryHandler>()
                .AddScoped<GetActOccurrenceQueryHandler>()
                .AddScoped<RecordStudentPresentHandler>()
                .AddScoped<MarkAllPresentHandler>()
                .AddScoped<SealActOccurrenceHandler>()
                .BuildServiceProvider();

            CrmClient = Substitute.For<ICrmAdminClient>();
            Client = new AttendanceAdminClient(
                services.GetRequiredService<IServiceScopeFactory>(),
                Substitute.For<IBookingAdminClient>(),
                CrmClient,
                NullLogger<AttendanceAdminClient>.Instance);
        }

        public ActOccurrence Occurrence(PlatformActorId host, PlatformActorId? conductor, TenantId? tenant = default, bool studioLess = false)
        {
            var occ = ActOccurrence.Open(
                studioLess ? null : tenant ?? Tenant, AttSlotId.New(), TrustSubjectRef.From(host), DateTimeOffset.UtcNow.AddHours(1),
                conductor: conductor is { } c ? TrustSubjectRef.From(c) : null);
            _store.Add(occ);
            return occ;
        }
    }
}
