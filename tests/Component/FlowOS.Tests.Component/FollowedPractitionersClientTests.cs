// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13732: «Обрані» shows of a followed teacher only what their public page shows. A page that is not public keeps the name, so the mark can be taken off;
// a locked account is not listed. The real client runs over the real handler; the stores are doubles.
public sealed class FollowedPractitionersClientTests
{
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly IEdgeRepository _edges = Substitute.For<IEdgeRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly IPractitionerHiddenActors _hidden = Substitute.For<IPractitionerHiddenActors>();

    [Theory]
    [InlineData(true, "taught", "taught", new[] { "Хатха" })]
    [InlineData(false, "taught", null, null)]
    [InlineData(true, "380671234567", null, null)]
    public async Task TheRow_CarriesThePageAndTheDirections_OnlyOfAPublicPage(bool published, string slug, string? rowSlug, string[]? disciplines)
    {
        var teacher = Follow(published, slug);
        Hide();

        var row = Assert.Single(await Client().GetAsync(_student, CancellationToken.None));

        Assert.Equal(teacher, row.ActorId);
        Assert.Equal("Ірина Вербицька", row.DisplayName);
        Assert.Equal(rowSlug, row.Slug);
        Assert.Equal(disciplines, row.Disciplines);
    }

    [Fact]
    public async Task ALockedAccount_IsNotListed()
    {
        var teacher = Follow(published: true, "taught");
        Hide(teacher);

        Assert.Empty(await Client().GetAsync(_student, CancellationToken.None));
    }

    private PlatformActorId Follow(bool published, string slug)
    {
        var teacher = PlatformActorId.New();
        var profile = PractitionerProfile.Create(teacher, "Ірина Вербицька");
        profile.SetSlug(PractitionerSlug.FromStored(slug));
        profile.SetDisciplines([new PractitionerDiscipline("Хатха", "yoga", DisciplineElement.Fire)]);
        if (published)
            profile.Activate();
        _profiles.FindByActorAsync(teacher, Arg.Any<CancellationToken>()).Returns(profile);
        _edges.GetFollowedActorsAsync(_student, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PlatformActorId>>([teacher]));
        return teacher;
    }

    private void Hide(params PlatformActorId[] actors) =>
        _hidden.GetAsync(HidingLevels.Everywhere, Arg.Any<CancellationToken>()).Returns(Task.FromResult(new HiddenActorSet(true, actors)));

    private FollowedPractitionersClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_edges).AddSingleton(_profiles).AddSingleton(_hidden);
        services.AddScoped<GetFollowedActorsHandler>();
        return new FollowedPractitionersClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }
}
