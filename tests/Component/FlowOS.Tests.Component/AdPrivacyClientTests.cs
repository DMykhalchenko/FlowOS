// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Integrations;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — whose ad brought the visitor: the owner of the class, a teacher in a rented hall included, and only one whose connection is on.
public sealed class AdPrivacyClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Hall = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private readonly IAdsConversionConnectionRepository _connections = Substitute.For<IAdsConversionConnectionRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();

    private AdPrivacyClient Client(AdPage landing, bool flagOn = true, string? country = "UA", string query = "?fbclid=click")
    {
        var path = landing switch
        {
            AdPage.Class c => $"/events/{c.SlotId}/book",
            AdPage.Teacher teacher => $"/p/{Uri.EscapeDataString(teacher.Slug)}",
            AdPage.Space space => $"/s/{space.Slug}",
            _ => "/",
        };
        var visit = new AdVisit();
        visit.Capture($"https://flowos.test{path}{query}", country);
        var services = new ServiceCollection();
        services.AddSingleton(_connections).AddSingleton(_tenants).AddSingleton(_profiles).AddSingleton(_slots);
        services.AddSingleton<IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>().AddScoped<GetPublicProfileBySlugHandler>();
        IReleaseFlagGate gate = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.IntegrationsAdsConversions) : new OnlyReleaseFlagGate();
        return new AdPrivacyClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), gate, visit);
    }

    private AdPage.Class TeachersClassInTheHall()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(
            Hall, "Hatha", new TimeRange(Now, Now.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: SlotOwner.Practitioner(Teacher));
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        var profile = PractitionerProfile.Create(Teacher, "Олена");
        _profiles.FindByActorAsync(Teacher, Arg.Any<CancellationToken>()).Returns(profile);
        return new AdPage.Class(slot.Id.Value);
    }

    private void ConnectTheTeacher()
    {
        var connection = TeacherAdsConversionConnection.For(Teacher);
        connection.Connect(MetaDatasetId.Parse("123456789012345"), "cipher", AcceptedProcessingTerms.Accept(1, Teacher.Value, Now), Now);
        _connections.FindForTeacherAsync(Teacher, Arg.Any<CancellationToken>()).Returns(connection);
    }

    [Fact]
    public async Task ATeachersClassInARentedHall_IsTheTeachersAd_NeverTheHalls()
    {
        var page = TeachersClassInTheHall();
        ConnectTheTeacher();

        var owner = await Client(page).OwnerOfAsync(page, CancellationToken.None);

        Assert.Equal(new AdPrivacyOwner($"teacher:{Teacher.Value:N}", "Олена", IsTeacher: true, "click"), owner);
        await _connections.DidNotReceive().FindForSpaceAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ATeacherWithoutAConnection_HasNoLink_EvenWhenTheHallHasOne()
    {
        var page = TeachersClassInTheHall();
        var hall = SpaceAdsConversionConnection.For(Hall);
        hall.Connect(MetaDatasetId.Parse("123456789012345"), "cipher", AcceptedProcessingTerms.Accept(1, Guid.NewGuid(), Now), Now);
        _connections.FindForSpaceAsync(Hall, Arg.Any<CancellationToken>()).Returns(hall);

        Assert.Null(await Client(page).OwnerOfAsync(page, CancellationToken.None));
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsEvenRead()
    {
        var page = TeachersClassInTheHall();
        ConnectTheTeacher();
        _slots.ClearReceivedCalls();

        Assert.Null(await Client(page, flagOn: false).OwnerOfAsync(page, CancellationToken.None));

        Assert.Empty(_slots.ReceivedCalls());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATeachersPage_HasTheLinkOnlyWhenThePageIsPublic(bool published)
    {
        ConnectTheTeacher();
        var profile = PractitionerProfile.Create(Teacher, "Олена");
        if (published)
        {
            profile.AddDiscipline(new PractitionerDiscipline("Vinyasa", "Yoga", DisciplineElement.Wood));
            profile.Activate();
        }
        _profiles.FindBySlugAsync(profile.Slug, Arg.Any<CancellationToken>()).Returns(profile);

        var owner = await Client(new AdPage.Teacher(profile.Slug.Value)).OwnerOfAsync(new AdPage.Teacher(profile.Slug.Value), CancellationToken.None);

        Assert.Equal(published ? new AdPrivacyOwner($"teacher:{Teacher.Value:N}", "Олена", IsTeacher: true, "click") : null, owner);
    }

    [Fact]
    public async Task AMalformedTeacherSlug_IsNobodys()
    {
        var page = new AdPage.Teacher("не адреса");
        Assert.Null(await Client(page).OwnerOfAsync(page, CancellationToken.None));
    }

    [Fact]
    public async Task AnotherOwnersPage_HasNoLink_ThoughTheVisitorStillCountsForTheirOwn()
    {
        var landing = TeachersClassInTheHall();
        ConnectTheTeacher();
        var halls = ScheduleSlot.CreateHistoricalFixture(Hall, "Hatha", new TimeRange(Now, Now.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: SlotOwner.Studio(Hall));
        _slots.FindByIdAsync(halls.Id, Arg.Any<CancellationToken>()).Returns(halls);

        var client = Client(landing);

        Assert.Null(await client.OwnerOfAsync(new AdPage.Class(halls.Id.Value), CancellationToken.None));
        Assert.NotNull(await client.ArrivedForAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("UA", true)]
    [InlineData("US", true)]
    [InlineData("DE", false)]
    [InlineData("gb", false)]
    [InlineData("CH", false)]
    [InlineData("NO", false)]
    [InlineData("XX", false)]
    [InlineData("T1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public async Task OnlyACountryWhereItMayBeSent_Counts(string? country, bool counts)
    {
        var page = TeachersClassInTheHall();
        ConnectTheTeacher();

        Assert.Equal(counts, await Client(page, country: country).OwnerOfAsync(page, CancellationToken.None) is not null);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?utm_source=facebook")]
    [InlineData("?fbclid=")]
    [InlineData("?fbclid=a%20b")]
    public async Task AVisitWithoutAClickOfAnAd_IsNotCounted(string query)
    {
        var page = TeachersClassInTheHall();
        ConnectTheTeacher();

        Assert.Null(await Client(page, query: query).OwnerOfAsync(page, CancellationToken.None));
    }

    [Theory]
    [InlineData("/s/dyhannia", "Space")]
    [InlineData("/s/dyhannia/plans/3f2504e0-4f89-11d3-9a0c-0305e82c3301/buy", "Space")]
    [InlineData("/s/dyhannia/book/3f2504e0-4f89-11d3-9a0c-0305e82c3301", "Class")]
    [InlineData("/events/3f2504e0-4f89-11d3-9a0c-0305e82c3301/book", "Class")]
    [InlineData("/p/olena", "Teacher")]
    [InlineData("/", null)]
    [InlineData("/classes", null)]
    public void TheLandingPage_NamesTheOwner(string path, string? kind) =>
        Assert.Equal(kind, AdVisit.LandingOf(new Uri("https://flowos.test" + path))?.GetType().Name);
}
