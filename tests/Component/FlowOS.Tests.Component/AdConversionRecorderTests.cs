// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Integrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — whose conversion a booking is, and that a failure here never reaches the person who booked.
public sealed class AdConversionRecorderTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Hall = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid VisitorKey = Guid.NewGuid();
    private static readonly AdVisitor OfTheSpace = new($"space:{Hall.Value:N}", VisitorKey, "click", "Mozilla/5.0");
    private static readonly AdVisitor OfTheTeacher = new($"teacher:{Teacher.Value:N}", VisitorKey, "click", "Mozilla/5.0");
    private static readonly Guid BookingId = Guid.NewGuid();

    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IAdClickPermissionRepository _permissions = Substitute.For<IAdClickPermissionRepository>();
    private readonly IPendingAdsConversionRepository _pending = Substitute.For<IPendingAdsConversionRepository>();
    private readonly IAdsConversionConnectionRepository _connections = Substitute.For<IAdsConversionConnectionRepository>();

    public AdConversionRecorderTests()
    {
        // Both are connected and the browser is known to both, so only the owner of the class decides whose row is written.
        var hall = SpaceAdsConversionConnection.For(Hall);
        hall.Connect(MetaDatasetId.Parse("123456789012345"), "cipher", AcceptedProcessingTerms.Accept(2, Guid.NewGuid(), Now), Now);
        _connections.FindForSpaceAsync(Hall, Arg.Any<CancellationToken>()).Returns(hall);
        var teacher = TeacherAdsConversionConnection.For(Teacher);
        teacher.Connect(MetaDatasetId.Parse("123456789012345"), "cipher", AcceptedProcessingTerms.Accept(2, Teacher.Value, Now), Now);
        _connections.FindForTeacherAsync(Teacher, Arg.Any<CancellationToken>()).Returns(teacher);
        _permissions.FindAsync(new AdsRecipient.Space(Hall), VisitorKey, Arg.Any<CancellationToken>()).Returns(SpaceAdClickPermission.Of(Hall, VisitorKey));
        _permissions.FindAsync(new AdsRecipient.Teacher(Teacher), VisitorKey, Arg.Any<CancellationToken>()).Returns(TeacherAdClickPermission.Of(Teacher, VisitorKey));
    }

    private AdConversionRecorder Recorder(bool flagOn = true)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_slots).AddSingleton(_permissions).AddSingleton(_pending).AddSingleton<TimeProvider>(new Clock()).AddSingleton(_connections).AddScoped<AllowAdClickHandler>().AddScoped<RecordAdsConversionHandler>();
        IReleaseFlagGate gate = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.IntegrationsAdsConversions) : new OnlyReleaseFlagGate();
        return new AdConversionRecorder(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), gate, NullLogger<AdConversionRecorder>.Instance);
    }

    private Guid ClassInTheHall(SlotOwner owner)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Hall, "Hatha", new TimeRange(Now, Now.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: owner);
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        return slot.Id.Value;
    }

    [Fact]
    public async Task ATeachersClassInARentedHall_IsTheTeachers_NeverTheHalls()
    {
        await Recorder().BookedAsync(OfTheTeacher, ClassInTheHall(SlotOwner.Practitioner(Teacher)), BookingId);

        await _pending.Received(1).RecordAsync(
            Arg.Is<PendingAdsConversion>(c => ((TeacherPendingAdsConversion)c).ActorId == Teacher && c.SubjectId == BookingId && c.Kind == AdsConversionKind.Booking && c.VisitorKey == VisitorKey),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASpacesOwnClass_IsTheSpaces()
    {
        await Recorder().BookedAsync(OfTheSpace, ClassInTheHall(SlotOwner.Studio(Hall)), BookingId);

        await _pending.Received(1).RecordAsync(Arg.Is<PendingAdsConversion>(c => ((SpacePendingAdsConversion)c).TenantId == Hall), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task WithTheFlagOff_OrWithoutTheVisitorsKey_NothingIsEvenRead(bool flagOn, bool hasKey)
    {
        var slot = ClassInTheHall(SlotOwner.Studio(Hall));
        _slots.ClearReceivedCalls();

        await Recorder(flagOn).BookedAsync(hasKey ? OfTheSpace : null, slot, BookingId);

        Assert.Empty(_slots.ReceivedCalls());
        Assert.Empty(_pending.ReceivedCalls());
    }

    [Fact]
    public async Task AFailure_NeverReachesThePersonWhoBooked()
    {
        _pending.RecordAsync(Arg.Any<PendingAdsConversion>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException("db"));

        await Recorder().BookedAsync(OfTheSpace, ClassInTheHall(SlotOwner.Studio(Hall)), BookingId);

        Assert.Single(_pending.ReceivedCalls());
    }

    // The ad was the hall's and the class is the teacher's: neither is told.
    [Fact]
    public async Task AnAdOfOneOwner_NeverCountsABookingWithAnother()
    {
        await Recorder().BookedAsync(OfTheSpace, ClassInTheHall(SlotOwner.Practitioner(Teacher)), BookingId);

        Assert.Empty(_pending.ReceivedCalls());
        Assert.Empty(_permissions.ReceivedCalls());
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
