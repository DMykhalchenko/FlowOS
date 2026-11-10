// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9982 / D52-V2 — the eight-item checklist of a SPACE's public page. Every item is computed from the facts the page and its markup read, so each «done» is read beside its «not done» on the same tenant: a checklist that
// answered «done» for everything — or «not done» — could not pass.
public sealed class SpaceVisibilityChecklistTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);

    private static Tenant Bare(string slug = "prostir") => Tenant.Create(TenantId.New(), "Простір Дихання", slug);

    private static Tenant Complete()
    {
        var tenant = Bare();
        tenant.SetAbout("Простір для дихальних практик і йоги на Подолі");
        tenant.UpdateStudioSettings("owner@x.test", "вул. Сагайдачного, 12", "Київ", "+380501112233", "https://maps.app.goo.gl/abc123", Tenant.DefaultTimeZoneId, new GeoCoordinates(50.4627, 30.5167), Now);
        return tenant;
    }

    private static StudioBusinessFacts Facts(Tenant tenant, string? image = "cover") =>
        new(image, tenant.Coordinates?.Latitude, tenant.Coordinates?.Longitude, [], false);

    private static PublicClassSlot Slot(int daysAhead, PublicClassStatus status = PublicClassStatus.Open) =>
        new(Guid.NewGuid(), "Хатха", Now.AddDays(daysAhead), Now.AddDays(daysAhead).AddHours(1), 10, 0, status, 20000);

    private static SpaceVisibilityChecklist Build(Tenant tenant, string? image = "cover", string[]? taught = null, params PublicClassSlot[] slots) =>
        SpaceVisibilityChecklist.For(tenant, Facts(tenant, image), taught ?? ["hatha-yoga"], slots, Now);

    [Fact]
    public void ACompleteSpaceIsEightOfEight_AndABareOneIsNotDoneOnEveryItemItLacks()
    {
        var complete = Build(Complete(), slots: Slot(3));
        var bare = Build(Bare(), image: null, taught: [], slots: []);

        Assert.Equal((8, 8, true), (complete.DoneCount, complete.Total, complete.IsComplete));
        Assert.All(complete.Items, i => Assert.True(i.Done, i.Item.ToString()));

        // The bare space has a slug that is not a phone, so the page address is the one item it already has.
        Assert.Equal(1, bare.DoneCount);
        Assert.True(bare[VisibilityItem.PageAddress].Done);
        Assert.All(bare.Items.Where(i => i.Item != VisibilityItem.PageAddress), i => Assert.False(i.Done, i.Item.ToString()));
    }

    [Fact]
    public void ThePhotoIsTheSameImageTheMarkupUses()
    {
        var tenant = Complete();

        Assert.True(Build(tenant, image: "cover")[VisibilityItem.Photo].Done);
        Assert.False(Build(tenant, image: null)[VisibilityItem.Photo].Done);
        Assert.False(Build(tenant, image: "  ")[VisibilityItem.Photo].Done);
    }

    [Fact]
    public void TheAddressCountsOnlyWithAPointOnTheMap()
    {
        var withAddressOnly = Bare();
        withAddressOnly.UpdateStudioSettings("owner@x.test", "вул. Сагайдачного, 12", "Київ", null, null, Tenant.DefaultTimeZoneId, null, Now);

        Assert.False(Build(withAddressOnly)[VisibilityItem.AddressOnMap].Done);
        Assert.True(Build(Complete())[VisibilityItem.AddressOnMap].Done);
    }

    [Fact]
    public void TheClassesAreTheOnesTheMarkupNames_OpenAndInsideTwoWeeks()
    {
        var tenant = Complete();
        var inside = Slot(3);
        var edge = Slot(14);
        var tooFar = Slot(15);
        var past = Slot(-1);
        var closed = Slot(4, PublicClassStatus.Cancelled);

        var checklist = Build(tenant, slots: [inside, edge, tooFar, past, closed]);

        var item = checklist[VisibilityItem.ClassesInTwoWeeks];
        Assert.True(item.Done);
        Assert.Equal(JsonLdSchemas.UpcomingInWindow([inside, edge, tooFar, past, closed], Now).Count(), item.Count);
        Assert.False(Build(tenant, slots: [tooFar, past])[VisibilityItem.ClassesInTwoWeeks].Done);
        Assert.Equal(0, Build(tenant, slots: [])[VisibilityItem.ClassesInTwoWeeks].Count);
    }

    [Fact]
    public void ThePageAddressIsNotDone_WhileItIsAPhoneNumber()
    {
        var phoneSlug = Build(Bare("380501112233"));
        var wordSlug = Build(Bare("prostir"));

        Assert.False(phoneSlug[VisibilityItem.PageAddress].Done);
        Assert.True(phoneSlug[VisibilityItem.PageAddress].PageAddressIsPhone);
        Assert.True(wordSlug[VisibilityItem.PageAddress].Done);
    }

    [Fact]
    public void ThePhoneTheMapLinkAndTheDirectionsEachDecideTheirOwnItem()
    {
        var noPhone = Bare();
        noPhone.UpdateStudioSettings("owner@x.test", "вул. Сагайдачного, 12", "Київ", null, "https://maps.app.goo.gl/abc123", Tenant.DefaultTimeZoneId, new GeoCoordinates(50.4627, 30.5167), Now);

        var checklist = Build(noPhone, taught: []);

        Assert.False(checklist[VisibilityItem.Phone].Done);
        Assert.True(checklist[VisibilityItem.GoogleMapsLink].Done);
        Assert.False(checklist[VisibilityItem.Disciplines].Done);
        Assert.True(Build(noPhone, taught: ["hatha-yoga"])[VisibilityItem.Disciplines].Done);
    }
}
