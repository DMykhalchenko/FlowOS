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

// #6696 — «Переглянути публічно» on the practitioner's own profile. /p/{slug} resolves only for an Active
// profile, so a slug alone is not enough: a draft profile has one and its page says not-found.
public sealed class PractitionerProfilePageViewPublicTests : FlowOSTestContext
{
    public PractitionerProfilePageViewPublicTests()
    {
        Services.AddSingleton(Substitute.For<IPractitionerClient>());
        Services.AddSingleton(Substitute.For<IPersonAvatarClient>());
    }

    [Fact]
    public void PublicProfile_OffersTheLinkToItsPublicPage_BesideEdit()
    {
        Services.AddSingleton<IProfileHeroClient>(new Hero(slug: "daria-koval", isPublic: true, hasProfile: true));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a.pf-view-public")));
        Assert.Equal("/p/daria-koval", cut.Find("a.pf-view-public").GetAttribute("href"));
        // The neighbour it sits beside, so the absence cases below are not an artefact of a page that failed to render.
        Assert.NotEmpty(cut.FindAll("a.pf-edit"));
    }

    [Fact]
    public void DraftProfile_HasASlug_ButNoLinkToAPageThatWouldNotResolve()
    {
        Services.AddSingleton<IProfileHeroClient>(new Hero(slug: "daria-koval", isPublic: false, hasProfile: true));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a.pf-edit")));
        Assert.Empty(cut.FindAll("a.pf-view-public"));
    }

    [Fact]
    public void HostWithoutAPractitionerProfile_HasNoPublicPage_AndNoLink()
    {
        Services.AddSingleton<IProfileHeroClient>(new Hero(slug: null, isPublic: false, hasProfile: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Daria Koval", cut.Markup));
        Assert.Empty(cut.FindAll("a.pf-view-public"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<PractitionerProfilePage>());
    }

    private sealed class Hero(string? slug, bool isPublic, bool hasProfile) : IProfileHeroClient
    {
        public Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, bool isTeacher, CancellationToken ct) =>
            Task.FromResult<ProfileHeroDto?>(new ProfileHeroDto(
                DisplayName: "Daria Koval", Location: null, Bio: null, PracticeYears: null, ClassCount: 0,
                ShowPracticeTime: false, ShowGallery: false, GalleryRefs: [], AvatarRef: null,
                DisciplineNames: [], PrimaryElement: "wood", AuraWeights: new Dictionary<string, double>(),
                IsHost: isHost, Slug: slug, AttendedEvents: [], TaughtEvents: [], Halls: [],
                HasPractitionerProfile: hasProfile, IsPublic: isPublic));

        public Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
