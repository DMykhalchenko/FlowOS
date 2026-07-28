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

public sealed class CreateStudioInstructorPageTests : FlowOSTestContext
{
    private readonly FakeStudioInstructorClient _client = new();
    private readonly Guid _tenantId = Guid.NewGuid();

    public CreateStudioInstructorPageTests()
    {
        Services.AddSingleton<IStudioInstructorClient>(_client);
    }

    [Fact]
    public void Renders_DisplayName_Field()
    {
        var cut = RenderPage(_tenantId);

        Assert.NotEmpty(cut.FindAll("input[name=instructor-name]"));
    }

    [Fact]
    public void Save_Calls_Create_With_Entered_DisplayName()
    {
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=instructor-name]").Change("Olena Koval");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.Equal(_tenantId, _client.LastTenantId.Value);
            Assert.Equal("Olena Koval", _client.LastDisplayName);
        });
    }

    [Fact]
    public void Navigates_To_Instructor_Roster_After_Successful_Create()
    {
        // #3335 — lands on the roster so the just-created instructor is visible (was /practitioner/venues,
        // which lists spaces only, making a successful create look like a no-op).
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=instructor-name]").Change("Ihor T.");
        cut.Find("form").Submit();

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.EndsWith("/practitioner/instructors", nav.Uri));
    }

    [Fact]
    public void Without_Tenant_Shows_Forbidden_And_Does_Not_Create()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "NoTenant"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateStudioInstructorPage>());

        Assert.Empty(cut.FindAll("input[name=instructor-name]"));
        Assert.False(_client.CreateCalled);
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
            .AddChildContent<CreateStudioInstructorPage>());
    }

    private sealed class FakeStudioInstructorClient : IStudioInstructorClient
    {
        public bool CreateCalled { get; private set; }
        public TenantId LastTenantId { get; private set; }
        public string LastDisplayName { get; private set; } = string.Empty;

        public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, CancellationToken cancellationToken)
        {
            CreateCalled = true;
            LastTenantId = tenantId;
            LastDisplayName = displayName;
            return Task.FromResult(new StudioInstructorDto(Guid.NewGuid(), displayName, null));
        }

        public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioInstructorDto>>([]);
    }
}
