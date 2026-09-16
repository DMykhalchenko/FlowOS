// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Profile;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5699 — a teacher's own «Де викладала» list is studio-focus (ProfileEventRow spec → API,
// `Focus="Studio"`), and PractitionerProfilePage.RowAvatarRef has always taken that branch. It read
// ProfileEventItemDto.StudioPhotoUrl, which this builder never wrote, so every such row fell back to a
// monogram for a studio whose logo the public pages render — a broken feature indistinguishable from a
// design choice. The builder now reads Tenant.LogoRef from the tenant lookup it was already doing.
//
// The negative control is in the same assertion, not a separate test: a studio with NO logo must still
// come back null. Without it, a builder that stamped some constant onto every row would pass.
public sealed class ProfileHeroStudioFaceTests
{
    [Fact]
    public async Task StudioFocusRow_CarriesTheStudioLogo_AndNullForAStudioWithout()
    {
        var withLogo = Tenant.Create(TenantId.New(), "Синтез", "syntez");
        // `u.` is the live scope for a tenant logo — migration 20260814225318 retagged every `t.%` logo
        // ref to `u.%` (#4109) so it is readable on the public surfaces. A fixture in the retired scope
        // would pass here (the builder is a passthrough) while documenting a shape that cannot occur.
        withLogo.SetLogo("u.syntez.logo");
        var withoutLogo = Tenant.Create(TenantId.New(), "Простір", "prostir");

        var lit = Slot(withLogo.Id, "Ранкова");
        var dark = Slot(withoutLogo.Id, "Вечірня");

        var items = await ProfileHeroClient.BuildEventsAsync(
            [Sealed(lit, withLogo), Sealed(dark, withoutLogo)],
            EventDetail(lit, dark),
            Tenants(withLogo, withoutLogo),
            Taxonomy(),
            PersonAvatar(),
            CancellationToken.None);

        var syntez = Assert.Single(items, i => i.StudioName == "Синтез");
        var prostir = Assert.Single(items, i => i.StudioName == "Простір");

        Assert.Equal("u.syntez.logo", syntez.StudioPhotoUrl);
        Assert.Null(prostir.StudioPhotoUrl);
    }

    private static ScheduleSlot Slot(TenantId tenantId, string title)
    {
        // The rows this builder projects are SEALED occurrences — always in the past, which Create()
        // refuses (schedule.slot_start_in_past). CreateHistoricalFixture is the seam for exactly that.
        var start = DateTimeOffset.UtcNow.AddDays(-3);
        return ScheduleSlot.CreateHistoricalFixture(
            tenantId, title, new TimeRange(start, start.AddHours(1)),
            capacity: 10, "yoga", hallId: null);
    }

    private static SealedOccurrenceRef Sealed(ScheduleSlot slot, Tenant tenant) =>
        new(slot.Id.Value, tenant.Id.Value, DateTimeOffset.UtcNow);

    private static GetEventDetailHandler EventDetail(params ScheduleSlot[] slots)
    {
        var repository = Substitute.For<IScheduleSlotRepository>();
        repository.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(slots.FirstOrDefault(s => s.Id == (ScheduleSlotId)call[0])));

        return new GetEventDetailHandler(
            repository,
            Substitute.For<IStudioInstructorRepository>(),
            Substitute.For<IHallRepository>());
    }

    private static ITenantRepository Tenants(params Tenant[] tenants)
    {
        var repository = Substitute.For<ITenantRepository>();
        repository.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(tenants.FirstOrDefault(t => t.Id == (TenantId)call[0])));
        return repository;
    }

    private static IDisciplineTaxonomyReader Taxonomy() => Substitute.For<IDisciplineTaxonomyReader>();

    private static IPersonAvatarClient PersonAvatar()
    {
        var client = Substitute.For<IPersonAvatarClient>();
        client.GetManyAsync(Arg.Any<IReadOnlyCollection<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>()));
        return client;
    }
}
