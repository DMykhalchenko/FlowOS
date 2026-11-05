// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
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

// #9518 — a profile that is not Active is invisible to search and has no public page, and the owner must be told. Draft carries the
// publish key; Suspended is not the owner's to lift, so it has the text and no key. Board: PublicProfileOwnDraft / PublicProfileOwnSuspended.
public sealed class PractitionerProfilePageInactiveNoticeTests : FlowOSTestContext
{
    private readonly IPractitionerClient _practitioner = Substitute.For<IPractitionerClient>();
    private readonly Guid _profileId = Guid.NewGuid();
    private string _status = "Draft";

    public PractitionerProfilePageInactiveNoticeTests()
    {
        Services.AddSingleton(_practitioner);
        Services.AddSingleton(Substitute.For<IPersonAvatarClient>());
        Services.AddSingleton<IProfileHeroClient>(new Hero(() => _status));
        _practitioner.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<PractitionerProfileDto?>(new PractitionerProfileDto(
                _profileId, Guid.NewGuid(), "Daria Koval", "daria-koval", _status, [], [], null, null, new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.Zero))));
        _practitioner.ActivateProfileAsync(Arg.Any<PractitionerProfileId>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _status = "Active";
                return Task.FromResult<PractitionerProfileDto>(null!);
            });
    }

    [Fact]
    public void Draft_ShowsTheNoticeWithThePublishKey()
    {
        _status = "Draft";

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pp-notice")));
        Assert.NotEmpty(cut.FindAll(".pp-notice button.flow-btn-publish"));
    }

    [Fact]
    public void Suspended_ShowsADifferentNotice_WithNoPublishKey()
    {
        _status = "Suspended";

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pp-notice")));
        Assert.Empty(cut.FindAll("button.flow-btn-publish"));
        var draft = RenderDraftText();
        Assert.NotEqual(draft, cut.Find(".pp-notice p").TextContent);
    }

    [Fact]
    public void Active_ShowsNoNotice()
    {
        _status = "Active";

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a.pf-edit")));
        Assert.Empty(cut.FindAll(".pp-notice"));
    }

    [Fact]
    public void PublishKey_ActivatesTheProfile_AndTheNoticeGoesWithoutAReload()
    {
        _status = "Draft";
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pp-notice button.flow-btn-publish")));

        cut.Find(".pp-notice button.flow-btn-publish").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".pp-notice")));
        _practitioner.Received(1).ActivateProfileAsync(new PractitionerProfileId(_profileId), Arg.Any<CancellationToken>());
    }

    private string RenderDraftText()
    {
        var previous = _status;
        _status = "Draft";
        var draft = RenderPage();
        draft.WaitForAssertion(() => Assert.NotEmpty(draft.FindAll(".pp-notice p")));
        _status = previous;
        return draft.Find(".pp-notice p").TextContent;
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<PractitionerProfilePage>());
    }

    private sealed class Hero(Func<string> status) : IProfileHeroClient
    {
        public Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, bool isTeacher, CancellationToken ct) =>
            Task.FromResult<ProfileHeroDto?>(new ProfileHeroDto(
                DisplayName: "Daria Koval", Location: null, Bio: null, PracticeYears: null, ClassCount: 0,
                ShowPracticeTime: false, ShowGallery: false, GalleryRefs: [], AvatarRef: null,
                DisciplineNames: [], PrimaryElement: "wood", AuraWeights: new Dictionary<string, double>(),
                IsHost: isHost, Slug: "daria-koval", AttendedEvents: [], TaughtEvents: [], Halls: [],
                HasPractitionerProfile: true, IsPublic: status() == "Active", ProfileStatus: status()));

        public Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
