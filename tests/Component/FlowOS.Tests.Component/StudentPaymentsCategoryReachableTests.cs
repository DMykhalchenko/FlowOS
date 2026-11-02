using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Settings;
using FlowOS.Web.Payments;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// #2571 — THE «ОПЛАТА» TAB COULD NEVER BE OPENED BY ANYONE WHO NEEDED IT.
//
// It was listed, and its body rendered, only for a person who ALREADY had a saved card. A card is saved
// by paying for a class, and the only screen that shows your cards was behind that tab. A room whose
// door is inside the room.
//
// The claim under test is the one a real person makes on their first day: I have no card, and I can
// still open my payments settings and be told what belongs there.
public sealed class StudentPaymentsCategoryReachableTests : FlowOSTestContext
{
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _actorId = Guid.NewGuid();

    public StudentPaymentsCategoryReachableTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        Services.AddSingleton<IDisciplineTaxonomyReader>(new EmptyTaxonomy());
        Services.AddSingleton<StudentOnboardingState>();

        // The person has NO stored card — the state every account starts in, and the one that used to
        // make this whole surface disappear.
        Services.AddSingleton<IStudentPaymentMethodsClient>(new NoCardsClient());
        Services.AddSingleton<IStudentClient>(new NoProfileClient());
    }

    [Fact]
    public void WithNoStoredCard_ThePaymentsCategoryStillOpens_AndSaysWhatBelongsThere()
    {
        // D52-N1 / #9332: a student is a person who holds no creator role, not one with a facet set.
        Services.AddScoped<FlowOS.Web.Security.IClientPermissionCheck, ClaimsRolePermissionCheck>();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?active=payment-methods");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<SettingsPage>());

        // The body renders at all (before #2571 the switch had no matching case for someone card-less,
        // so nothing rendered) — and it renders its EMPTY state, which is the normal first state. The empty
        // state is now the shared FlowEmptyState primitive (.fes), not the bespoke .spm-muted line (#2900).
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fes")));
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
