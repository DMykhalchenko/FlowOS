// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11392 — the demo teacher's profile is Active after every seed, so the class sheet of a demo class draws the «›» to the teacher's page (#4801 draws it only for a public profile). A stand that already exists
// gets it too: the helper reads the state (Draft) and does nothing for anything else.
public sealed class DemoTeacherProfileTests
{
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly IServiceProvider _services;

    public DemoTeacherProfileTests()
    {
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.TryGetElement("Hatha", out Arg.Any<string>()!).Returns(call =>
        {
            call[1] = "Earth";
            return true;
        });

        _services = new ServiceCollection()
            .AddSingleton(_profiles)
            .AddSingleton(taxonomy)
            .AddSingleton(new AddDisciplineHandler(_profiles, taxonomy))
            .AddSingleton(new ActivatePractitionerProfileHandler(_profiles))
            .BuildServiceProvider();
    }

    private PractitionerProfile TheProfile()
    {
        var profile = PractitionerProfile.Create(Actor, "Демо Викладач");
        _profiles.FindByActorAsync(Actor, Arg.Any<CancellationToken>()).Returns(profile);
        _profiles.FindAsync(profile.Id, Arg.Any<CancellationToken>()).Returns(profile);
        return profile;
    }

    private Task EnsureAsync() => DemoTeacherProfile.EnsureActiveAsync(_services, Actor, "Hatha", "Yoga", CancellationToken.None);

    [Fact]
    public async Task ADraftProfileWithNoDiscipline_GetsTheScenariosDiscipline_AndIsActivated()
    {
        var profile = TheProfile();

        await EnsureAsync();

        Assert.Equal(PractitionerStatus.Active, profile.Status);
        Assert.Equal(["Hatha"], profile.Disciplines.Select(d => d.Name));
    }

    [Fact]
    public async Task ADraftProfileThatHasADiscipline_KeepsOnlyIt_AndIsActivated()
    {
        var profile = TheProfile();
        profile.AddDiscipline(new PractitionerDiscipline("Hatha", "Yoga", DisciplineElement.Earth));

        await EnsureAsync();

        Assert.Equal(PractitionerStatus.Active, profile.Status);
        Assert.Single(profile.Disciplines);
    }

    [Fact]
    public async Task ASecondRun_ChangesNothing_AndSavesNothing()
    {
        var profile = TheProfile();
        await EnsureAsync();
        _profiles.ClearReceivedCalls();

        await EnsureAsync();

        Assert.Equal(PractitionerStatus.Active, profile.Status);
        Assert.Single(profile.Disciplines);
        await _profiles.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Theory]
    [InlineData(PractitionerStatus.Suspended)]
    [InlineData(PractitionerStatus.Deleted)]
    public async Task AProfileThatIsNotADraft_IsLeftAsItIs(PractitionerStatus status)
    {
        var profile = TheProfile();
        profile.AddDiscipline(new PractitionerDiscipline("Hatha", "Yoga", DisciplineElement.Earth));
        if (status == PractitionerStatus.Suspended)
            profile.Suspend("test");
        else
            profile.Delete();

        await EnsureAsync();

        Assert.Equal(status, profile.Status);
    }

    [Fact]
    public async Task NoProfileAtAll_IsNothingToDo()
    {
        _profiles.FindByActorAsync(Actor, Arg.Any<CancellationToken>()).Returns((PractitionerProfile?)null);

        await EnsureAsync();

        await _profiles.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }
}
