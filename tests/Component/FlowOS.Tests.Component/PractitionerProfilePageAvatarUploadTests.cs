using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Profile;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #2492 — the avatar upload sibling to #2487's gallery fix: a domain rejection was caught and
// discarded (`catch (InvalidOperationException) { }`), and an oversized file was a bare `return` —
// both left the user with zero feedback. There was also no generic catch-all at all, so an
// unexpected exception would have propagated uncaught (the #2453 crash class), not just been silent.
//
// #2681 — the upload now writes the PERSON's face (IPersonAvatarClient), not the practitioner profile's.
// Every assertion below is unchanged: it is the same control, the same three failures, the same feedback —
// only the store behind it moved, which is exactly what these tests must keep true.
public sealed class PractitionerProfilePageAvatarUploadTests : FlowOSTestContext
{
    private readonly PlatformActorId _actorId = new(Guid.NewGuid());
    private readonly FakePersonAvatarClient _avatars;

    public PractitionerProfilePageAvatarUploadTests()
    {
        _avatars = new FakePersonAvatarClient();
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient());
        Services.AddSingleton<IPersonAvatarClient>(_avatars);
        Services.AddSingleton<IProfileHeroClient>(new FakeProfileHeroClient());

        // The canvas is the browser's job and a bUnit DOM has none, so the crop's browser half is stubbed;
        // what is under test is what this PAGE does with what comes back.
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        // #4146 — the sheet is a top-layer <dialog>; the component promotes it before painting.
        JSInterop.Setup<bool>("flowosCrop.promote", _ => true).SetResult(true);
    }

    // Registered per test, never once in the ctor with a mutated field afterwards: bUnit resolves an
    // interop stub the first time it matches and keeps that answer, so a later mutation silently leaves the
    // earlier case still under assertion.
    private void StubCrop(string result) =>
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult(result);

    // "cropped" — stands in for canvas output; the point is that it is NOT what was picked.
    private const string CroppedBase64 = "Y3JvcHBlZA==";

    // #2933 — the avatar is a FlowUpload now, so a pick opens the CROP EDITOR and nothing is stored until
    // confirm. Every assertion below is the same three failures and the same feedback; only the gesture
    // that reaches them gained a step, which is exactly what these tests must keep true.
    [Fact]
    public void OversizedCrop_ShowsWarningMessage_InsteadOfSilentReturn()
    {
        // The guard moved to the CROPPED output (spec §7): the pick is no longer refused, so the oversized
        // bytes have to come back from the crop, not go in with the file. A 6 MB canvas result, over the
        // control's 5 MB budget.
        StubCrop(Convert.ToBase64String(new byte[6 * 1024 * 1024]));

        var cut = RenderPage();
        PickAndConfirm(cut);

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-warning", alert.ClassName);
        });
        Assert.Equal(0, _avatars.SetCalls);
    }

    // The browser could not decode what was picked. Before #2933 this case did not exist on this page;
    // unwired, it would be a closed editor and no explanation (#3033).
    [Fact]
    public void UndecodableImage_ShowsWarningMessage_NotASilentClose()
    {
        StubCrop("error");

        var cut = RenderPage();
        PickAndConfirm(cut);

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-warning", alert.ClassName);
        });
        Assert.Equal(0, _avatars.SetCalls);
    }

    [Fact]
    public void DomainRejectsUpload_ShowsWarningMessage_InsteadOfSwallowedException()
    {
        StubCrop(CroppedBase64);
        _avatars.NextSetThrows = new InvalidOperationException("media.invalid_content_type");
        var cut = RenderPage();

        PickAndConfirm(cut);

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-warning", alert.ClassName);
        });
    }

    [Fact]
    public void UnexpectedException_IsCaught_AndShownAsError_NotUncaught()
    {
        StubCrop(CroppedBase64);
        var cut = RenderPage();

        // A generic (non-InvalidOperationException) failure must not propagate uncaught — assert the
        // component tree is still alive and rendering, not blown up by an unhandled exception.
        _avatars.NextSetThrows = new TimeoutException("simulated infra failure");
        PickAndConfirm(cut);

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-error", alert.ClassName);
        });
    }

    [Fact]
    public void CroppedUpload_StoresTheCropAndNotTheOriginal_AndClearsAnyPriorMessage()
    {
        StubCrop(CroppedBase64);
        var cut = RenderPage();

        PickAndConfirm(cut);

        cut.WaitForAssertion(() => Assert.Equal(1, _avatars.SetCalls));
        Assert.Empty(cut.FindAll("[role=alert]"));

        // The assertion the whole task exists for, at the page level: what reached the store is the framed
        // area, not the file the person picked. A control that opened an editor and uploaded the original
        // underneath would pass every other test here and every screenshot.
        Assert.Equal("cropped", _avatars.LastBytesAsText);
    }

    // Cancelling must leave exactly the state that existed before the pick — nothing stored, nothing said.
    [Fact]
    public void CancellingTheCrop_StoresNothing()
    {
        StubCrop(CroppedBase64);
        var cut = RenderPage();
        Pick(cut);

        cut.Find(".fu-ghost").Click();

        Assert.Equal(0, _avatars.SetCalls);
        Assert.Empty(cut.FindAll("[role=alert]"));
        Assert.Empty(cut.FindAll(".fu-sheet"));
    }

    private void Pick(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));
        cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("the original picked bytes", "photo.jpg", contentType: "image/jpeg"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fu-sheet")));
    }

    private void PickAndConfirm(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        Pick(cut);
        cut.Find(".fu-crop-acts .fu-trigger").Click();
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.Value.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerProfilePage>());
    }

    private sealed class FakeProfileHeroClient : IProfileHeroClient
    {
        public Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, bool isTeacher, CancellationToken ct) =>
            Task.FromResult<ProfileHeroDto?>(new ProfileHeroDto(
                DisplayName: "Daria Koval", Location: null, Bio: null, PracticeYears: null, ClassCount: 0,
                ShowPracticeTime: false, ShowGallery: false, GalleryRefs: [], AvatarRef: null,
                DisciplineNames: [], PrimaryElement: "wood", AuraWeights: new Dictionary<string, double>(),
                IsHost: false, Slug: "daria-koval", AttendedEvents: [], TaughtEvents: [], Halls: []));

        public Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    // The face's own client — where the upload actually goes now.
    private sealed class FakePersonAvatarClient : IPersonAvatarClient
    {
        public int SetCalls { get; private set; }
        public Exception? NextSetThrows { get; set; }

        /// What actually arrived — the only way to tell a real crop from a control that opened an editor
        /// and stored the original underneath it (#2933).
        public string? LastBytesAsText { get; private set; }

        public Task<string> SetAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
        {
            SetCalls++;
            using var reader = new StreamReader(stream);
            LastBytesAsText = reader.ReadToEnd();
            if (NextSetThrows is { } ex) { NextSetThrows = null; throw ex; }
            return Task.FromResult("p.actor.image");
        }

        public Task<string?> GetAsync(PlatformActorId actorId, CancellationToken ct) =>
            Task.FromResult<string?>(null);
        public Task<IReadOnlyDictionary<Guid, string>> GetManyAsync(
            IReadOnlyCollection<PlatformActorId> actorIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
        public Task ClearAsync(PlatformActorId actorId, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        private static PractitionerProfileDto Profile() => new(
            Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "daria-koval", "Active",
            Disciplines: [], GalleryRefs: [], Location: null, Bio: null, CreatedAtUtc: DateTimeOffset.UtcNow);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId id, CancellationToken ct) =>
            Task.FromResult<PractitionerProfileDto?>(Profile());
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId id, string contentType, Stream stream, long size, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId id, string? itemRef, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId id, string itemRef, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId id, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken ct) =>
            throw new NotSupportedException();
        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId id, string city, CancellationToken ct) =>
            Task.FromResult(Profile());
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId id, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId id, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
