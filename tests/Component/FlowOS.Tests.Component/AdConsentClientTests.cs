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

// #13976 — who the visitor is asked about: the owner of the class, a teacher in a rented hall included, and only one whose connection is on.
public sealed class AdConsentClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Hall = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private readonly IAdsConversionConnectionRepository _connections = Substitute.For<IAdsConversionConnectionRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();

    private AdConsentClient Client(bool flagOn = true)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_connections).AddSingleton(_tenants).AddSingleton(_profiles).AddSingleton(_slots);
        services.AddSingleton<IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>().AddScoped<GetPublicProfileBySlugHandler>();
        IReleaseFlagGate gate = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.IntegrationsAdsConversions) : new OnlyReleaseFlagGate();
        return new AdConsentClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), gate);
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
    public async Task ATeachersClassInARentedHall_AsksAboutTheTeacher_NeverTheHall()
    {
        var page = TeachersClassInTheHall();
        ConnectTheTeacher();

        var ask = await Client().AskForAsync(page, CancellationToken.None);

        Assert.Equal(new AdConsentAsk($"teacher:{Teacher.Value:N}", "Олена"), ask);
        await _connections.DidNotReceive().FindForSpaceAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ATeacherWithoutAConnection_IsNotAskedAbout_EvenWhenTheHallHasOne()
    {
        var page = TeachersClassInTheHall();
        var hall = SpaceAdsConversionConnection.For(Hall);
        hall.Connect(MetaDatasetId.Parse("123456789012345"), "cipher", AcceptedProcessingTerms.Accept(1, Guid.NewGuid(), Now), Now);
        _connections.FindForSpaceAsync(Hall, Arg.Any<CancellationToken>()).Returns(hall);

        Assert.Null(await Client().AskForAsync(page, CancellationToken.None));
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsEvenRead()
    {
        var page = TeachersClassInTheHall();
        ConnectTheTeacher();
        _slots.ClearReceivedCalls();

        Assert.Null(await Client(flagOn: false).AskForAsync(page, CancellationToken.None));

        Assert.Empty(_slots.ReceivedCalls());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATeachersPage_AsksOnlyWhenThePageIsPublic(bool published)
    {
        ConnectTheTeacher();
        var profile = PractitionerProfile.Create(Teacher, "Олена");
        if (published)
        {
            profile.AddDiscipline(new PractitionerDiscipline("Vinyasa", "Yoga", DisciplineElement.Wood));
            profile.Activate();
        }
        _profiles.FindBySlugAsync(profile.Slug, Arg.Any<CancellationToken>()).Returns(profile);

        var ask = await Client().AskForAsync(new AdPage.Teacher(profile.Slug.Value), CancellationToken.None);

        Assert.Equal(published ? new AdConsentAsk($"teacher:{Teacher.Value:N}", "Олена") : null, ask);
    }

    [Fact]
    public async Task AMalformedTeacherSlug_AsksNobody() =>
        Assert.Null(await Client().AskForAsync(new AdPage.Teacher("не адреса"), CancellationToken.None));
}
