using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components.Pages;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class DiscoverPageTests : FlowOSTestContext
{
    private static readonly Guid ActorGuid = Guid.NewGuid();

    public DiscoverPageTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");

        Services.AddSingleton<IScheduleSlotRepository>(new FakeScheduleSlotRepository());
        Services.AddSingleton<IStudioInstructorRepository>(new FakeStudioInstructorRepository());
        Services.AddSingleton<ITenantRepository>(new FakeTenantRepository());
        Services.AddScoped<GetPublicOpenSlotsHandler>();

        // DiscoveryFeedSource is internal to FlowOS.Web; register the concrete type by reflection
        // so DiscoverPage's @inject resolves without exposing it via InternalsVisibleTo.
        var discoverySourceType = typeof(DiscoverPage).Assembly.GetType("FlowOS.Web.Feed.DiscoveryFeedSource")!;
        Services.AddScoped(discoverySourceType);
    }

    [Fact]
    public void DiscoverPage_RendersCalendarShell_ForAuthenticatedUser()
    {
        var authState = BuildAuthState(ActorGuid);
        var cut = Render<DiscoverPage>(p => p.AddCascadingValue(authState));

        cut.WaitForAssertion(() => Assert.Contains("fcal-shell", cut.Markup));
    }

    [Fact]
    public void DiscoverPage_WhenNoSlots_StillRendersGridWithEmptyNote()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "Alice")], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<DiscoverPage>(p => p.AddCascadingValue(authState));

        cut.WaitForAssertion(() =>
        {
            // The barrel scaffold stays rendered when empty (keeps calendar shape + navigation)...
            Assert.Contains("fcal-week", cut.Markup);
            // ...with the empty message as a quiet note, not a full-screen replacement.
            Assert.Contains("fcal-empty-note", cut.Markup);
        });
    }

    private static Task<AuthenticationState> BuildAuthState(Guid actorId)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.Name, "Alice"),
            new Claim("platform_actor_id", actorId.ToString())
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        return Task.FromResult(new AuthenticationState(user));
    }

    private sealed class FakeScheduleSlotRepository : IScheduleSlotRepository
    {
        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<ScheduleSlot?>(null);

        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken cancellationToken)
            => Task.FromResult<ScheduleSlot?>(null);

        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlot>>([]);

        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(0);

        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlot>>([]);

        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlot>>([]);

        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlot>>([]);

        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlot>>([]);

        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleSlot>>([]);

        public Task AddAsync(ScheduleSlot slot, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class FakeStudioInstructorRepository : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<StudioInstructor?>(null);

        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>([]);

        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>([]);

        public Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class FakeTenantRepository : ITenantRepository
    {
        public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken)
            => Task.FromResult<Tenant?>(null);

        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
            => Task.FromResult<Tenant?>(null);

        public Task AddAsync(Tenant tenant, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
