using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Memberships;
using FlowOS.Web.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #3961 — the student's own membership, read from the student's own surface.
//
// The defect this file exists for is the one a unit test cannot see: BOTH halves were self-consistently
// correct and they disagreed only on WHICH KEY they used. A membership is written under the tenant's CRM
// ClientId (the admin picker and the booking page both resolve one), and the profile read it back by the
// ASP.NET Identity user id — so every student holding a valid membership saw an empty list, with no
// error anywhere. Same shape as #2965, one module over; CrossRoleConvergenceScenario is its sibling.
//
// So the test is deliberately made of the REAL write path and the REAL read class, joined at the seam:
// ResolveOrCreateLinkedClientHandler → CreateMembershipHandler on one side, the production
// StudentMembershipClient (resolved from a real container, as the circuit resolves it) on the other.
// Asserting through hand-composed handlers would only mirror the client's own composition, and it is
// exactly that composition which was wrong.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class StudentSeesTheirOwnMembershipScenario
{
    private readonly ScenarioWorld _world;

    public StudentSeesTheirOwnMembershipScenario(ScenarioWorld world) => _world = world;

    [Fact]
    public async Task AMembershipIssuedAgainstTheirCrmClient_IsVisibleOnTheirOwnProfile()
    {
        var tenant = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());

        await StudioExistsAsync(tenant, "Studio Syntez");
        var crmClientId = await StudioIssuesMembershipAsync(tenant, actor, "sofia@example.test");

        // The very thing the defect denied: the write key and the read key are DIFFERENT identifiers.
        // Without this line the test could pass on a coincidence rather than on the fix — the same
        // omission that let the defect ship, and the same guard as
        // ResumeLiqPayCheckoutHandlerTests.TheEqualityAboveIsNotVacuous_… (owner ruling, 2026-08-12).
        Assert.NotEqual(actor.Value, crmClientId);

        var mine = await ReadOwnMembershipsAsync(actor);

        var membership = Assert.Single(mine);
        Assert.Equal(crmClientId, membership.Membership.ClientId);
        Assert.Equal("Безліміт", membership.Membership.PlanName);
        Assert.Equal(tenant.Value, membership.TenantId);
        Assert.Equal("Studio Syntez", membership.TenantName);
    }

    // The control the instrument needs before its "yes" means anything: the same read, for a person who
    // holds no membership, must come back empty. Without it, a client that returned every membership in
    // the database would pass the test above.
    [Fact]
    public async Task AnotherStudentsMembership_IsNotVisibleOnThisStudentsProfile()
    {
        var tenant = TenantId.New();
        var holder = new PlatformActorId(Guid.NewGuid());
        var stranger = new PlatformActorId(Guid.NewGuid());

        await StudioExistsAsync(tenant, "Studio Prostir");
        await StudioIssuesMembershipAsync(tenant, holder, "holder@example.test");
        // The stranger is a client of the same studio — so this is not answering "empty" merely because
        // no CRM row exists for them.
        await using (var crmDb = new CrmDbContext(_world.OptionsFor<CrmDbContext>()))
        {
            await new ResolveOrCreateLinkedClientHandler(new ClientRepository(crmDb)).HandleAsync(
                new ResolveOrCreateLinkedClientCommand(tenant, stranger, "stranger@example.test"),
                CancellationToken.None);
        }

        Assert.Single(await ReadOwnMembershipsAsync(holder));
        Assert.Empty(await ReadOwnMembershipsAsync(stranger));
    }

    // A student is a client of several studios and CRM mints a SEPARATE ClientId in each, so "my
    // memberships" is a read over a set of ids, not one — the reason the query takes a collection.
    [Fact]
    public async Task MembershipsFromTwoStudios_BothAppear_UnderTheirOwnClientIds()
    {
        var syntez = TenantId.New();
        var prostir = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());

        await StudioExistsAsync(syntez, "Syntez");
        await StudioExistsAsync(prostir, "Prostir");
        var atSyntez = await StudioIssuesMembershipAsync(syntez, actor, "nomad@example.test");
        var atProstir = await StudioIssuesMembershipAsync(prostir, actor, "nomad@example.test");

        // Two studios, two client rows, one person — the premise of the cross-tenant read.
        Assert.NotEqual(atSyntez, atProstir);

        var mine = await ReadOwnMembershipsAsync(actor);

        Assert.Equal(2, mine.Count);
        Assert.Contains(mine, m => m.TenantId == syntez.Value && m.Membership.ClientId == atSyntez);
        Assert.Contains(mine, m => m.TenantId == prostir.Value && m.Membership.ClientId == atProstir);
    }

    // ── the two sides, each through its own real path ────────────────────────────────────────────────

    private async Task StudioExistsAsync(TenantId tenant, string name)
    {
        await using var db = new PlatformDbContext(_world.OptionsFor<PlatformDbContext>());
        var repository = new TenantRepository(db);
        await repository.AddAsync(
            Tenant.Create(tenant, name, $"studio-{tenant.Value:N}"), CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
    }

    /// The write path the admin picker and the storefront purchase both end in: resolve the person to
    /// this studio's CRM client, then issue the membership against THAT id.
    private async Task<Guid> StudioIssuesMembershipAsync(TenantId tenant, PlatformActorId actor, string email)
    {
        await using var crmDb = new CrmDbContext(_world.OptionsFor<CrmDbContext>());
        var crmClientId = await new ResolveOrCreateLinkedClientHandler(new ClientRepository(crmDb))
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenant, actor, email), CancellationToken.None);

        await using var membershipsDb = new MembershipsDbContext(_world.OptionsFor<MembershipsDbContext>());
        await new CreateMembershipHandler(new MembershipRepository(membershipsDb)).HandleAsync(
            new CreateMembershipCommand(
                tenant, new MembershipClientId(crmClientId.Value), "Безліміт", Visits: 10,
                ValidFrom: DateTimeOffset.UtcNow.AddDays(-1), ValidUntil: DateTimeOffset.UtcNow.AddMonths(1)),
            CancellationToken.None);

        return crmClientId.Value;
    }

    /// The read path: the production StudentMembershipClient, given only what the profile page has —
    /// the platform actor from the signed-in principal's claim.
    private async Task<IReadOnlyList<StudioMembershipDto>> ReadOwnMembershipsAsync(PlatformActorId actor)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<StudioTime>();
        services.AddDbContext<CrmDbContext>(o => o.UseNpgsql(_world.ConnectionString));
        services.AddDbContext<MembershipsDbContext>(o => o.UseNpgsql(_world.ConnectionString));
        services.AddDbContext<PlatformDbContext>(o => o.UseNpgsql(_world.ConnectionString));
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IMembershipRepository, MembershipRepository>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<GetClientMembershipsAcrossTenantsQueryHandler>();
        services.AddScoped<IStudentMembershipClient, StudentMembershipClient>();

        await using var provider = services.BuildServiceProvider();
        return await provider.GetRequiredService<IStudentMembershipClient>()
            .GetActiveMembershipsAsync(actor, CancellationToken.None);
    }
}
