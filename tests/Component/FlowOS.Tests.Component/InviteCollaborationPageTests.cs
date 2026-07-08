using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class InviteCollaborationPageTests : FlowOSTestContext
{
    private readonly FakeCollaborationClient _collaborationClient = new();
    private readonly FakePractitionerLookupClient _practitionerClient = new();
    private readonly Guid _tenantId = Guid.NewGuid();

    public InviteCollaborationPageTests()
    {
        Services.AddSingleton<ICollaborationClient>(_collaborationClient);
        Services.AddSingleton<IPractitionerClient>(_practitionerClient);
    }

    [Fact]
    public void Renders_Handle_Field()
    {
        var cut = RenderPage(_tenantId);

        Assert.NotEmpty(cut.FindAll("input[name=collab-handle]"));
    }

    [Fact]
    public void Save_Resolves_Handle_And_Invites_With_Resolved_Ids()
    {
        var actorId = Guid.NewGuid();
        var profileId = Guid.NewGuid();
        _practitionerClient.BySlug["olena-yoga"] = new PublicPractitionerProfileDto(
            profileId, actorId, "Olena", "olena-yoga", null, [], []);

        var cut = RenderPage(_tenantId);

        cut.Find("input[name=collab-handle]").Change("olena-yoga");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("olena-yoga", _practitionerClient.LastSlug);
            Assert.True(_collaborationClient.InviteCalled);
            Assert.Equal(_tenantId, _collaborationClient.LastTenantId.Value);
            Assert.Equal(actorId, _collaborationClient.LastActorId.Value);
            Assert.Equal(profileId, _collaborationClient.LastProfileId.Value);
        });
    }

    [Fact]
    public void Save_Strips_Leading_At_From_Handle()
    {
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=collab-handle]").Change("@olena-yoga");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("olena-yoga", _practitionerClient.LastSlug));
    }

    [Fact]
    public void Unknown_Handle_Shows_NotFound_And_Does_Not_Invite()
    {
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=collab-handle]").Change("ghost");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.False(_collaborationClient.InviteCalled);
            Assert.Contains("No practitioner found", cut.Markup);
        });
    }

    [Fact]
    public void Without_Tenant_Shows_Forbidden_And_Does_Not_Invite()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "NoTenant"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<InviteCollaborationPage>());

        Assert.Empty(cut.FindAll("input[name=collab-handle]"));
        Assert.False(_collaborationClient.InviteCalled);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid tenantId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<InviteCollaborationPage>());
    }

    private sealed class FakeCollaborationClient : ICollaborationClient
    {
        public bool InviteCalled { get; private set; }
        public TenantId LastTenantId { get; private set; }
        public PlatformActorId LastActorId { get; private set; }
        public PractitionerProfileId LastProfileId { get; private set; }

        public Task<CollaborationDto> InviteAsync(TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CancellationToken cancellationToken)
        {
            InviteCalled = true;
            LastTenantId = tenantId;
            LastActorId = actorId;
            LastProfileId = profileId;
            return Task.FromResult(new CollaborationDto(
                Guid.NewGuid(), tenantId.Value, actorId.Value, profileId.Value, "Invited", false));
        }

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);
        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(true);   // no collaborations seeded above
        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> DeclineAsync(CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> PauseAsync(CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> ResumeAsync(CollaborationId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakePractitionerLookupClient : IPractitionerClient
    {
        public Dictionary<string, PublicPractitionerProfileDto> BySlug { get; } = [];
        public string? LastSlug { get; private set; }

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
        {
            LastSlug = slug;
            BySlug.TryGetValue(slug, out var profile);
            return Task.FromResult(profile);
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetAvatarAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
