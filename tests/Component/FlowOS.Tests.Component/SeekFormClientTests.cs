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

    [Fact]
    public async Task TheGeneralForm_SendsItsOwnCity_WithNoSpaceAndNoTeacher()
    {
        var client = Client();

        await client.SendAsync(Student, client.General(), Chosen(SessionFormat.Group) with { City = "kyiv", District = "podil" }, CancellationToken.None);

        var request = Assert.Single(_added);
        Assert.Equal(Podil, request.Place);
        Assert.Null(request.PractitionerId);
        Assert.Null(request.StudioHintId);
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

    private static SeekFormTarget SpaceTarget(TenantId space) =>
        new(SeekTargetKind.Space, "dykhannia", "Простір Дихання", null, null, space, null, Podil, []);

    private static SeekFormTarget TeacherTarget(PlatformActorId teacher) =>
        new(SeekTargetKind.Teacher, "maria", "Марія Бондар", null, null, null, teacher, null, []);

    [Fact]
    public async Task GetSent_StatesTheRequestOnlyToItsSender()
    {
        var request = SessionInterestRequest.Seek(
            Student, null, new SeekWhen(SeekDays.Monday, PartsOfDay.Morning, null), SessionFormat.Group, null, Space, Now, "Yin Yoga", Podil);
        _requests.FindAsync(request.Id, Arg.Any<CancellationToken>()).Returns(request);

        var own = await Client().GetSentAsync(Student, request.Id.Value, SpaceTarget(Space), CancellationToken.None);
        var other = await Client().GetSentAsync(new PlatformActorId(Guid.NewGuid()), request.Id.Value, SpaceTarget(Space), CancellationToken.None);

        Assert.NotNull(own);
        Assert.Equal(SeekDays.Monday, own.Request.Days);
        Assert.Equal(request.ExpiresAtUtc, own.ExpiresAtUtc);
        Assert.Null(other);
    }

    // Review of #12163: under another link «Запит надіслано» would name an addressee or a place the request never had.
    [Fact]
    public async Task GetSent_StatesTheRequestOnlyUnderTheLinkItWasSentThrough()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var throughSpace = SessionInterestRequest.Seek(
            Student, null, new SeekWhen(SeekDays.Monday, PartsOfDay.Morning, null), SessionFormat.Group, null, Space, Now, "Yin Yoga", Podil);
        var toTeacher = SessionInterestRequest.Seek(
            Student, teacher, new SeekWhen(SeekDays.Saturday, PartsOfDay.Morning, null), SessionFormat.Online, null, null, Now, "Yin Yoga", null);
        _requests.FindAsync(throughSpace.Id, Arg.Any<CancellationToken>()).Returns(throughSpace);
        _requests.FindAsync(toTeacher.Id, Arg.Any<CancellationToken>()).Returns(toTeacher);

        Assert.Null(await Client().GetSentAsync(Student, throughSpace.Id.Value, TeacherTarget(teacher), CancellationToken.None));
        Assert.Null(await Client().GetSentAsync(Student, throughSpace.Id.Value, SpaceTarget(new TenantId(Guid.NewGuid())), CancellationToken.None));
        Assert.Null(await Client().GetSentAsync(Student, toTeacher.Id.Value, TeacherTarget(new PlatformActorId(Guid.NewGuid())), CancellationToken.None));
        Assert.Null(await Client().GetSentAsync(Student, toTeacher.Id.Value, SpaceTarget(Space), CancellationToken.None));
        Assert.NotNull(await Client().GetSentAsync(Student, toTeacher.Id.Value, TeacherTarget(teacher), CancellationToken.None));
        Assert.NotNull(await Client().GetSentAsync(Student, throughSpace.Id.Value, SpaceTarget(Space), CancellationToken.None));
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
