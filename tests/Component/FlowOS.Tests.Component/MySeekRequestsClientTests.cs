// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

public sealed class MySeekRequestsClientTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task OnlyARequestSentToASpaceAlone_NamesThatSpaceAsItsAddressee()
    {
        var student = new PlatformActorId(Guid.NewGuid());
        var space = Tenant.Create(TenantId.New(), "Простір Дихання", "dykhannia");
        SessionInterestRequest Ask(PlatformActorId? teacher, TenantId? hint) => SessionInterestRequest.Seek(
            student, teacher, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionFormat.Group, null, hint, Now);

        var requests = Substitute.For<ISessionInterestRequestRepository>();
        requests.GetSeekOfStudentAsync(student, Arg.Any<CancellationToken>()).Returns(
            [Ask(null, space.Id), Ask(new PlatformActorId(Guid.NewGuid()), space.Id), Ask(null, null)]);
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(space.Id, Arg.Any<CancellationToken>()).Returns(space);
        var teachers = Substitute.For<IPractitionerProfileRepository>();
        teachers.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns([]);

        var services = new ServiceCollection()
            .AddSingleton(requests).AddSingleton(tenants).AddSingleton(teachers)
            .AddScoped<GetStudentSeekRequestsHandler>()
            .BuildServiceProvider();
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([]);
        var client = new MySeekRequestsClient(
            services.GetRequiredService<IServiceScopeFactory>(), taxonomy, Substitute.For<ICityReference>(), new Clock());

        var rows = await client.GetAsync(student, CancellationToken.None);

        Assert.Equal(["Простір Дихання", null, null], rows.Select(r => r.ToSpace));
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
