// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12147 layer 3 — the «Шукаю» form's client over the REAL SeekSessionHandler, its stores substituted: what the form sends is what the request
// stores, an online request names no city, and a request is stated back only to the person who sent it.
public sealed class SeekFormClientTests
{
    private static readonly DateTimeOffset Now = new(2099, 3, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Student = new(Guid.NewGuid());
    private static readonly TenantId Space = new(Guid.NewGuid());
    private static readonly SeekPlace Podil = new("kyiv", "podil");

    private readonly ISessionInterestRequestRepository _requests = Substitute.For<ISessionInterestRequestRepository>();
    private readonly List<SessionInterestRequest> _added = [];
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IWithheldTenants _withheld = Substitute.For<IWithheldTenants>();

    public SeekFormClientTests()
    {
        _requests.GetOpenOfStudentAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        _requests.AddAsync(Arg.Do<SessionInterestRequest>(_added.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
    }

    private SeekFormClient Client()
    {
        var cities = Substitute.For<ICityReference>();
        cities.TryGetBySlug("kyiv", out Arg.Any<City>()).Returns(call =>
        {
            call[1] = new City("kyiv", "Київ", "у Києві", []) { Districts = [new District("podil", "Поділ", "на Подолі")] };
            return true;
        });
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([new DisciplineTaxonomyEntry("Yin Yoga", "body", "Інь-йога")]);

        var services = new ServiceCollection()
            .AddSingleton(_requests)
            .AddSingleton(Substitute.For<IEdgeRepository>())
            .AddSingleton(Substitute.For<IPractitionerExistenceProbe>())
            .AddSingleton(taxonomy)
            .AddSingleton(cities)
            .AddSingleton(_tenants)
            .AddSingleton(_withheld)
            .AddSingleton(Substitute.For<ITenantTaughtDisciplinesReader>())
            .AddSingleton<TimeProvider>(new FixedClock(Now))
            .AddScoped<SeekSessionHandler>()
            .BuildServiceProvider();
        return new SeekFormClient(services.GetRequiredService<IServiceScopeFactory>(), taxonomy, cities);
    }

    private static SeekFormTarget SpaceTarget() =>
        new(SeekTargetKind.Space, "dykhannia", "Простір Дихання", "Поділ, Київ", null, Space, null, Podil, []);

    private static SeekFormState Chosen(SessionFormat format) =>
        new("Yin Yoga", format, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, SeekLevel.Beginner);

    [Fact]
    public async Task Send_FromASpaceLink_StoresAnOpenRequestWithTheSpaceAsHintAndPlace()
    {
        var id = await Client().SendAsync(Student, SpaceTarget(), Chosen(SessionFormat.Group), CancellationToken.None);

        var request = Assert.Single(_added);
        Assert.Equal(id, request.Id.Value);
        Assert.Null(request.PractitionerId);
        Assert.Equal(Space.Value, request.StudioHintId);
        Assert.Equal(Podil, request.Place);
        Assert.Equal(new SeekWhen(SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, null), request.When);
        Assert.Equal("Yin Yoga", request.Discipline);
        Assert.Equal(SeekLevel.Beginner, request.Level);
    }

    [Fact]
    public async Task Send_Online_NamesNoPlace()
    {
        await Client().SendAsync(Student, SpaceTarget(), Chosen(SessionFormat.Online), CancellationToken.None);

        var request = Assert.Single(_added);
        Assert.Equal(SessionFormat.Online, request.Format);
        Assert.Null(request.Place);
    }

    [Fact]
    public async Task GetSent_StatesTheRequestOnlyToItsSender()
    {
        var request = SessionInterestRequest.Seek(
            Student, null, new SeekWhen(SeekDays.Monday, PartsOfDay.Morning, null), SessionFormat.Group, null, Space, Now, "Yin Yoga", Podil);
        _requests.FindAsync(request.Id, Arg.Any<CancellationToken>()).Returns(request);

        var own = await Client().GetSentAsync(Student, request.Id.Value, CancellationToken.None);
        var other = await Client().GetSentAsync(new PlatformActorId(Guid.NewGuid()), request.Id.Value, CancellationToken.None);

        Assert.NotNull(own);
        Assert.Equal(SeekDays.Monday, own.State.Days);
        Assert.Equal(request.ExpiresAtUtc, own.ExpiresAtUtc);
        Assert.Null(other);
    }

    private Tenant SpaceAt(string slug)
    {
        var tenant = Tenant.Create(new TenantId(Guid.NewGuid()), "Простір Дихання", slug);
        _tenants.FindBySlugAsync(slug, Arg.Any<CancellationToken>()).Returns(tenant);
        return tenant;
    }

    // Review of #12161: the form of a space exists only where its other deeper addresses do (PublicSurfaceExistenceMiddleware); the door reads through here too.
    [Fact]
    public async Task FindSpace_AnActiveSpace_HasAForm()
    {
        SpaceAt("dykhannia");

        Assert.NotNull(await Client().FindSpaceAsync("dykhannia", CancellationToken.None));
    }

    [Fact]
    public async Task FindSpace_ASuspendedSpace_HasNoForm()
    {
        SpaceAt("dykhannia").Suspend("operator", "unpaid platform invoice", Now);

        Assert.Null(await Client().FindSpaceAsync("dykhannia", CancellationToken.None));
    }

    [Fact]
    public async Task FindSpace_AWithheldReviewSpace_HasNoForm()
    {
        var tenant = SpaceAt("review");
        _withheld.IsWithheldAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(true);

        Assert.Null(await Client().FindSpaceAsync("review", CancellationToken.None));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
