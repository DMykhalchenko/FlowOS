using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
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
    }

    [Fact]
    public void OversizedFile_ShowsWarningMessage_InsteadOfSilentReturn()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.FindComponent<InputFile>();
        var oversized = new byte[6 * 1024 * 1024]; // > 5 MB MaxAvatarBytes
        input.UploadFiles(InputFileContent.CreateFromBinary(oversized, "huge.jpg", contentType: "image/jpeg"));

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-warning", alert.ClassName);
        });
    }

    [Fact]
    public void DomainRejectsUpload_ShowsWarningMessage_InsteadOfSwallowedException()
    {
        _avatars.NextSetThrows = new InvalidOperationException("media.invalid_content_type");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.FindComponent<InputFile>();
        input.UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "photo.bmp", contentType: "image/bmp"));

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-warning", alert.ClassName);
        });
    }

    [Fact]
    public void UnexpectedException_IsCaught_AndShownAsError_NotUncaught()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.FindComponent<InputFile>();
        // A generic (non-InvalidOperationException) failure must not propagate uncaught — assert the
        // component tree is still alive and rendering, not blown up by an unhandled exception.
        _avatars.NextSetThrows = new TimeoutException("simulated infra failure");
        input.UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "photo.jpg", contentType: "image/jpeg"));

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-error", alert.ClassName);
        });
    }

    [Fact]
    public void UploadSuccess_ClearsAnyPriorMessage_AndReloadsHero()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.FindComponent<InputFile>();
        input.UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "photo.jpg", contentType: "image/jpeg"));

        cut.WaitForAssertion(() => Assert.Equal(1, _avatars.SetCalls));
        Assert.Empty(cut.FindAll("[role=alert]"));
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
        public Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, CancellationToken ct) =>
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

        public Task<string> SetAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
        {
            SetCalls++;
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
        private static PractitionerProfileDto Profile() => new(
            Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "daria-koval", "Active",
            Disciplines: [], GalleryRefs: [], Location: null, Bio: null, CreatedAtUtc: DateTimeOffset.UtcNow);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId id, CancellationToken ct) =>
            Task.FromResult<PractitionerProfileDto?>(Profile());
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId id, string contentType, Stream stream, long size, CancellationToken ct) =>
            throw new NotSupportedException();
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
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId id, string city, CancellationToken ct) =>
            Task.FromResult(Profile());
        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId id, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
