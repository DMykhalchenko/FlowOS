using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-401 (#14011) — the page of a plan and its first-party API both ask this client whether the space is there.
public sealed class MembershipPurchaseClientWithheldTests
{
    private static readonly PlatformActorId s_reviewer = PlatformActorId.New();

    [Theory]
    [InlineData(false, "nobody", true)]
    [InlineData(false, "stranger", true)]
    [InlineData(true, "nobody", false)]
    [InlineData(true, "stranger", false)]
    [InlineData(true, "reviewer", true)]
    public async Task AWithheldSpace_IsThere_OnlyForItsReviewAccount(bool withheld, string who, bool found)
    {
        var tenant = Tenant.Create(TenantId.New(), "Простір", "prostir");
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindBySlugAsync("prostir", Arg.Any<CancellationToken>()).Returns(tenant);
        var gate = Substitute.For<IWithheldTenants>();
        gate.IsWithheldAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(withheld);
        gate.IsReviewAccountOfAsync(tenant.Id, s_reviewer.Value, Arg.Any<CancellationToken>()).Returns(true);

        await using var provider = new ServiceCollection()
            .AddScoped(_ => tenants)
            .AddScoped(_ => gate)
            .AddScoped(_ => Substitute.For<IMembershipPlanRepository>())
            .AddScoped(_ => Substitute.For<IPaymentProviderConnectionsClient>())
            .BuildServiceProvider();
        var client = new MembershipPurchaseClient(provider.GetRequiredService<IServiceScopeFactory>());
        PlatformActorId? viewer = who switch { "reviewer" => s_reviewer, "stranger" => PlatformActorId.New(), _ => null };

        var context = await client.GetPurchaseContextAsync("prostir", Guid.NewGuid(), viewer, CancellationToken.None);

        Assert.Equal(found, context is not null);
    }
}
