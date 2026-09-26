// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Profile;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6364 — the taught list is a calendar: month groups in the order the query returns (newest first),
// each row stating how many came and linking to its class.
public sealed class PractitionerProfilePageTaughtListTests : FlowOSTestContext
{
    private static readonly Guid SeptemberSlot = Guid.NewGuid();
    private static readonly Guid AugustSlot = Guid.NewGuid();

    public PractitionerProfilePageTaughtListTests()
    {
        Services.AddSingleton(Substitute.For<IPractitionerClient>());
        Services.AddSingleton(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IProfileHeroClient>(new HeroWithTaughtClasses());
    }

    [Fact]
    public void TaughtClasses_AreGroupedByMonth_NewestFirst_AndEachRowOpensItsClass()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pf-list-month")));
        Assert.Equal(["September 2026", "August 2026"], cut.FindAll(".pf-list-month").Select(m => m.TextContent));

        var links = cut.FindAll("a.per--link").Select(a => a.GetAttribute("href")).ToList();
        Assert.Equal([$"/me/event/{SeptemberSlot}", $"/me/event/{AugustSlot}"], links);

        // The row states how many came, not how many booked: 7 present on a 12-seat class.
        Assert.Contains("7/12 present", cut.FindAll(".per-det")[0].TextContent);
        // No capacity on the slot → the count stands alone rather than «3/0».
        Assert.EndsWith("· 3 present", cut.FindAll(".per-det")[1].TextContent);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<PractitionerProfilePage>());
    }

    private sealed class HeroWithTaughtClasses : IProfileHeroClient
    {
        public Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, bool isTeacher, CancellationToken ct) =>
            Task.FromResult<ProfileHeroDto?>(new ProfileHeroDto(
                DisplayName: "Daria Koval", Location: null, Bio: null, PracticeYears: null, ClassCount: 2,
                ShowPracticeTime: false, ShowGallery: false, GalleryRefs: [], AvatarRef: null,
                DisciplineNames: [], PrimaryElement: "wood", AuraWeights: new Dictionary<string, double>(),
                IsHost: isHost, Slug: null, AttendedEvents: [],
                TaughtEvents:
                [
                    Row(SeptemberSlot, new DateTimeOffset(2026, 9, 16, 15, 30, 0, TimeSpan.Zero), capacity: 12, present: 7),
                    Row(AugustSlot, new DateTimeOffset(2026, 8, 20, 15, 30, 0, TimeSpan.Zero), capacity: 0, present: 3),
                ],
                Halls: []));

        public Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct) =>
            throw new NotSupportedException();

        private static ProfileEventItemDto Row(Guid slot, DateTimeOffset start, int capacity, int present) =>
            new(slot, "Вечірня Виньяса", start, start.AddHours(1), "Sunrise Yoga", "Daria Koval",
                CapacityTotal: capacity, PresentCount: present);
    }
}
