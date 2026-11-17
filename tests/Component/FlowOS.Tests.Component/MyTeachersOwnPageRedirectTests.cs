using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Settings;
using FlowOS.Web.Payments;
using FlowOS.Web.Student;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// D52-N17 (#10622) — the old `/settings?active=student-people` of a student leaves for «Мої викладачі» when Release.Menu.OwnPages is lit, with the query it carried; dark it stays the category.
public sealed class MyTeachersOwnPageRedirectTests : FlowOSTestContext
{
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _actorId = Guid.NewGuid();

    public MyTeachersOwnPageRedirectTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        Services.AddSingleton<IDisciplineTaxonomyReader>(new EmptyTaxonomy());
        Services.AddSingleton<IStudentPaymentMethodsClient>(new NoCardsClient());
        Services.AddSingleton<IStudentClient>(new NoProfileClient());
        Services.AddScoped<FlowOS.Web.Security.IClientPermissionCheck, ClaimsRolePermissionCheck>();

        // The redirect leaves the page while it is still being drawn; whatever the shell asks the authentication provider for in that window (not the cascaded value) must be answered, not
        // thrown as bUnit's «no authorization registered» — which surfaced only on a slower machine (#10622, seen in CI as MissingBunitAuthorizationException).
        this.AddAuthorization().SetAuthorized("student@example.com");
    }

    private string PathAndQuery => new Uri(Services.GetRequiredService<NavigationManager>().Uri).PathAndQuery;

    private void RenderSettingsAt(string url, bool flagOn)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            flagOn ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.MenuOwnPages) : new OffReleaseFlagGate());
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<SettingsPage>());
    }

    [Fact]
    public void FlagOn_TheOldCategoryLink_LeavesForTheOwnPage_WithItsQuery()
    {
        var teacher = Guid.NewGuid();

        RenderSettingsAt($"/settings?active=student-people&teacher={teacher}", flagOn: true);

        Assert.Equal($"/me/teachers?teacher={teacher}", PathAndQuery);
    }

    [Fact]
    public void FlagOff_TheOldCategoryLink_StaysOnSettings()
    {
        ComponentFactories.AddStub<FlowOS.Web.Components.Shared.Settings.MyTeachersSettingsBody>();

        RenderSettingsAt("/settings?active=student-people", flagOn: false);

        Assert.StartsWith("/settings", PathAndQuery);
    }

    private Task<AuthenticationState> AuthState()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", _tenantId.ToString()),
            new Claim("platform_actor_id", _actorId.ToString()),
        ], "test"));

        return Task.FromResult(new AuthenticationState(user));
    }

    private sealed class NoCardsClient : IStudentPaymentMethodsClient
    {
        public Task<bool> HasStoredPaymentMethodsAsync(Guid tenantId, Guid actorId, CancellationToken ct)
            => Task.FromResult(false);

        public Task<IReadOnlyList<StoredPaymentMethodDto>> GetStoredMethodsAsync(Guid tenantId, Guid actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StoredPaymentMethodDto>>([]);

        public Task<bool> RevokeStoredMethodAsync(Guid tenantId, Guid actorId, Guid methodId, CancellationToken ct)
            => Task.FromResult(false);
    }

    private sealed class NoProfileClient : IStudentClient
    {
        // A student who already chose disciplines, so the first-run gate does not hold: the claim under test is about the card, not the gate.
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<StudentProfileDto?>(new StudentProfileDto(Guid.NewGuid(), actorId.Value, "Student", "Active", ["Yoga"], false, null, new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero)));

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }

    private sealed class EmptyTaxonomy : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "wood";
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [];
    }
}
