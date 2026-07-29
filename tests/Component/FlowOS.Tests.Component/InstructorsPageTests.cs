using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #3335 — the roster that makes a created instructor visible. Before it, the create flow persisted the
// instructor but navigated to a page (venues) that never listed instructors, so it read as "nothing happened".
public sealed class InstructorsPageTests : FlowOSTestContext
{
    private readonly FakeStudioInstructorClient _client = new();
    private readonly Guid _tenantId = Guid.NewGuid();

    public InstructorsPageTests()
    {
        Services.AddSingleton<IStudioInstructorClient>(_client);
    }

    [Fact]
    public void Lists_The_Tenant_Instructors()
    {
        _client.Roster =
        [
            new StudioInstructorDto(Guid.NewGuid(), "Olena Koval", null),
            new StudioInstructorDto(Guid.NewGuid(), "Ihor Tkachenko", null),
        ];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() =>
        {
            var names = cut.FindAll(".ins-name");
            Assert.Equal(2, names.Count);
            Assert.Contains(names, n => n.TextContent.Contains("Olena Koval"));
            Assert.Contains(names, n => n.TextContent.Contains("Ihor Tkachenko"));
        });
        Assert.Equal(_tenantId, _client.LastListTenantId.Value);
    }

    // #3336 — an instructor with an uploaded avatar renders the image, not the placeholder glyph; one
    // with none still gets the pre-#3336 placeholder — the roster must not force a face on nobody.
    [Fact]
    public void Instructor_With_AvatarUrl_Renders_Image_Not_Placeholder()
    {
        _client.Roster =
        [
            new StudioInstructorDto(Guid.NewGuid(), "Olena Koval", null, "/media/olena-avatar"),
            new StudioInstructorDto(Guid.NewGuid(), "Ihor Tkachenko", null, null),
        ];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() =>
        {
            var images = cut.FindAll("img.ins-avatar-img");
            Assert.Single(images);
            Assert.Equal("/media/olena-avatar", images[0].GetAttribute("src"));
            // Ihor has no avatar — one placeholder glyph remains for him.
            Assert.Single(cut.FindAll("span.ins-avatar"));
        });
    }

    [Fact]
    public void Empty_Roster_Shows_Empty_State_With_Add_Cta()
    {
        _client.Roster = [];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".ins-card"));
            Assert.NotEmpty(cut.FindAll(".ins-add-cta"));
        });
    }

    [Fact]
    public void Load_Failure_Shows_A_Retryable_Error_Not_A_Crash()
    {
        // The sibling Web clients still carry the ADR-0014 circuit-scope DbContext race; a load throw must
        // degrade to a retryable error state, never bubble to the ErrorBoundary crash banner.
        _client.ThrowOnList = true;

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".ins-card"));
            var retry = cut.FindAll(".ins-add-cta");
            Assert.NotEmpty(retry);
        });

        // retry after the transient failure clears reloads the roster
        _client.ThrowOnList = false;
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Recovered Teacher", null)];
        cut.Find(".ins-add-cta").Click();

        cut.WaitForAssertion(() =>
            Assert.Contains(cut.FindAll(".ins-name"), n => n.TextContent.Contains("Recovered Teacher")));
    }

    [Fact]
    public void Add_Key_Navigates_To_The_Create_Form()
    {
        _client.Roster = [];
        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-add")));
        cut.Find(".ins-add").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/practitioner/instructors/new", nav.Uri);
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
            .AddChildContent<InstructorsPage>());
    }

    private sealed class FakeStudioInstructorClient : IStudioInstructorClient
    {
        public IReadOnlyList<StudioInstructorDto> Roster { get; set; } = [];
        public bool ThrowOnList { get; set; }
        public TenantId LastListTenantId { get; private set; }

        public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
            => Task.FromResult(new StudioInstructorDto(Guid.NewGuid(), displayName, null, avatarUrl));

        public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            LastListTenantId = tenantId;
            if (ThrowOnList)
                throw new InvalidOperationException("A second operation was started on this context instance");
            return Task.FromResult(Roster);
        }

        public Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => Task.FromResult("/media/fake-avatar");
    }
}
