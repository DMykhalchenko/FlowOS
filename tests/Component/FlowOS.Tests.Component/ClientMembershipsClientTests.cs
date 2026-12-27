// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Domain;
using FlowOS.Web.CRM;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

public sealed class ClientMembershipsClientTests
{
    // #13597 — board DeskStudents: a visit-counted membership says what is left; an unlimited one has no count.
    [Fact]
    public async Task ASummary_CarriesWhatIsLeft_AndNoCountForUnlimited()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var counted = new ClientDto(Guid.NewGuid(), "Anna", "Koval", null, null, "Active", GdprConsentGiven: true, IsErased: false);
        var unlimited = counted with { Id = Guid.NewGuid() };
        var repository = Substitute.For<IMembershipRepository>();
        repository.GetByClientsAsync(tenant, Arg.Any<IReadOnlyCollection<MembershipClientId>>(), Arg.Any<CancellationToken>())
            .Returns([Usable(tenant, counted.Id, "8 classes", false), Usable(tenant, unlimited.Id, "Unlimited", true)]);
        var services = new ServiceCollection()
            .AddSingleton(repository)
            .AddSingleton(new StudioTime(new ConfigurationBuilder().Build()))
            .AddScoped<GetUsableMembershipsForClientsQueryHandler>()
            .BuildServiceProvider();

        var summaries = await new ClientMembershipsClient(services.GetRequiredService<IServiceScopeFactory>())
            .GetSummariesAsync(tenant, [counted, unlimited], CancellationToken.None);

        Assert.Equal(8, summaries[counted.Id].RemainingVisits);
        Assert.Null(summaries[unlimited.Id].RemainingVisits);
    }

    private static Membership Usable(TenantId tenant, Guid client, string plan, bool isUnlimited)
        => Membership.Create(tenant, new MembershipClientId(client), plan, 8,
            new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero), isUnlimited);
}
