// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// D52-X66b (2) / DEC-433 (#12216) — once a teacher's online payments of the month are used up, a NEW class that can only be paid online is not created;
// a class that already exists keeps being saved, and a studio's class takes the studio's policy, which this gate does not read.
public sealed class NewPrepayClassTests
{
    private static readonly PlatformActorId Teacher = new(Guid.NewGuid());
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = new(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly PaymentTerms Prepay = PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.None);

    private sealed class FakeGate(bool closed) : INewPrepayClassGate
    {
        public List<PlatformActorId> Asked { get; } = [];

        public Task<bool> IsClosedAsync(PlatformActorId practitioner, CancellationToken cancellationToken)
        {
            Asked.Add(practitioner);
            return Task.FromResult(closed);
        }
    }

    private static CreateScheduleSlotHandler Single(FakeScheduleSlotRepository repo, FakeGate gate) =>
        new(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), prepayGate: gate);

    private static CreateSlotSeriesHandler Series(FakeScheduleSlotRepository repo, FakeGate gate) =>
        new(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), prepayGate: gate);

    private static CreateScheduleSlotCommand TeacherClass(PaymentTerms? terms) =>
        new(null, "Vinyasa", Start, Start.AddHours(1), 10, "Hatha", CreatedByActorId: Teacher, Location: "Park", PaymentTerms: terms);

    [Fact]
    public async Task AClosedGate_RefusesATeachersNewPrepayClass_AndWritesNothing()
    {
        var repo = new FakeScheduleSlotRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Single(repo, new FakeGate(closed: true)).HandleAsync(TeacherClass(Prepay), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.prepay_class", ex.Message);
        Assert.Equal(0, repo.Count);
    }

    [Fact]
    public async Task AClosedGate_StillAllowsAnOnSiteClass_AndAClassWithNoTermsSet()
    {
        var repo = new FakeScheduleSlotRepository();
        var gate = new FakeGate(closed: true);

        await Single(repo, gate).HandleAsync(TeacherClass(PaymentTerms.Default), CancellationToken.None);
        await Single(repo, gate).HandleAsync(TeacherClass(null), CancellationToken.None);

        Assert.Equal(2, repo.Count);
    }

    [Fact]
    public async Task AnOpenGate_AllowsATeachersPrepayClass()
    {
        var repo = new FakeScheduleSlotRepository();
        var gate = new FakeGate(closed: false);

        await Single(repo, gate).HandleAsync(TeacherClass(Prepay), CancellationToken.None);

        Assert.Equal([Teacher], gate.Asked);
        Assert.Equal(1, repo.Count);
    }

    [Fact]
    public async Task AStudiosClass_IsNeverAskedOfTheGate_ItTakesTheStudiosPolicy()
    {
        var repo = new FakeScheduleSlotRepository();
        var gate = new FakeGate(closed: true);

        await Single(repo, gate).HandleAsync(
            new CreateScheduleSlotCommand(Studio, "Vinyasa", Start, Start.AddHours(1), 10, "Hatha", Location: "Park", PaymentTerms: Prepay), CancellationToken.None);

        Assert.Empty(gate.Asked);
    }

    [Fact]
    public async Task AClosedGate_RefusesATeachersNewPrepaySeries()
    {
        var repo = new FakeScheduleSlotRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Series(repo, new FakeGate(closed: true)).HandleAsync(
            new CreateSlotSeriesCommand(null, "Vinyasa", Start, Start.AddHours(1), 10, RecurrenceFrequency.Weekly, "Hatha", OccurrenceCount: 3, CreatedByActorId: Teacher, Location: "Park", PaymentTerms: Prepay),
            CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.prepay_class", ex.Message);
        Assert.Equal(0, repo.Count);
    }

    [Fact]
    public async Task AClosedGate_RefusesChangingAnExistingTeachersClassToPrepay_ButNotSavingOneThatAlreadyIsPrepay()
    {
        var repo = new FakeScheduleSlotRepository();
        var onSite = ScheduleSlot.Create(null, "Vinyasa", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(Teacher));
        var already = ScheduleSlot.Create(null, "Yin", new TimeRange(Start.AddDays(1), Start.AddDays(1).AddHours(1)), 10, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(Teacher), paymentTerms: Prepay);
        await repo.AddAsync(onSite, CancellationToken.None);
        await repo.AddAsync(already, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(
            repo, new FakeHallRepository(), new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader(),
            prepayGate: new FakeGate(closed: true));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new UpdateScheduleSlotCommand(null, onSite.Id, "Vinyasa", Start, Start.AddHours(1), 10, "Hatha", PaymentTerms: (Prepay, false), RequestingActorId: Teacher), CancellationToken.None));
        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(null, already.Id, "Yin", Start.AddDays(1), Start.AddDays(1).AddHours(1), 10, "Hatha", PaymentTerms: (Prepay, false), RequestingActorId: Teacher), CancellationToken.None);

        Assert.Equal("platform.quota_exceeded.prepay_class", ex.Message);
    }
}
