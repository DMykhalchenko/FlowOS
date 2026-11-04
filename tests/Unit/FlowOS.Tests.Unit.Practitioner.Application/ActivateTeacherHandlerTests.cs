// SPDX-License-Identifier: Apache-2.0
using Xunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.Aggregates;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class ActivateTeacherHandlerTests
{
    private readonly FakePractitionerProfileRepository _repository = new();

    private ActivateTeacherHandler Handler() => new(_repository, new FakeDisciplineTaxonomyReader());

    private static ActivateTeacherCommand Command(PlatformActorId actor, string slug = "olena-koval", string discipline = "Yoga") =>
        new(actor, "Olena Koval", [(discipline, "Movement")], slug, "Київ");

    [Fact]
    public async Task Activate_StoresDisciplinesSlugAndPlace()
    {
        var actor = new PlatformActorId(Guid.NewGuid());

        var dto = await Handler().HandleAsync(Command(actor), CancellationToken.None);

        var profile = await _repository.FindByActorAsync(actor, CancellationToken.None);
        Assert.NotNull(profile);
        Assert.Equal("olena-koval", profile.Slug.Value);
        Assert.Equal("Київ", profile.Location?.City);
        Assert.Equal(["Yoga"], profile.Disciplines.Select(d => d.Name));
        Assert.Equal(profile.Id.Value, dto.Id);
    }

    [Fact]
    public async Task Activate_PublishesTheProfile()
    {
        var actor = new PlatformActorId(Guid.NewGuid());

        await Handler().HandleAsync(Command(actor), CancellationToken.None);

        var profile = await _repository.FindByActorAsync(actor, CancellationToken.None);
        Assert.Equal(PractitionerStatus.Active, profile!.Status);
    }

    [Fact]
    public async Task Activate_RunTwiceKeepsTheProfileActive()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        await Handler().HandleAsync(Command(actor), CancellationToken.None);

        await Handler().HandleAsync(Command(actor), CancellationToken.None);

        var profile = await _repository.FindByActorAsync(actor, CancellationToken.None);
        Assert.Equal(PractitionerStatus.Active, profile!.Status);
    }

    [Fact]
    public async Task Activate_DoesNotLiftASuspension()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var existing = PractitionerProfile.Create(actor, "Olena Koval");
        existing.Suspend("abuse");
        await _repository.AddAsync(existing, CancellationToken.None);

        await Handler().HandleAsync(Command(actor, existing.Slug.Value), CancellationToken.None);

        Assert.Equal(PractitionerStatus.Suspended, existing.Status);
    }

    [Fact]
    public async Task Activate_RefusesATakenSlugAndCreatesNothing()
    {
        await Handler().HandleAsync(Command(new PlatformActorId(Guid.NewGuid())), CancellationToken.None);
        var other = new PlatformActorId(Guid.NewGuid());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(Command(other), CancellationToken.None));

        Assert.Equal("practitioner.slug_already_taken", error.Message);
        Assert.Null(await _repository.FindByActorAsync(other, CancellationToken.None));
    }

    [Fact]
    public async Task Activate_RefusesAnUnknownDisciplineAndCreatesNothing()
    {
        var actor = new PlatformActorId(Guid.NewGuid());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(Command(actor, discipline: "Nonexistent"), CancellationToken.None));

        Assert.Equal("practitioner.discipline_unknown", error.Message);
        Assert.Null(await _repository.FindByActorAsync(actor, CancellationToken.None));
    }

    [Fact]
    public async Task Activate_RefusesNoDisciplines()
    {
        var actor = new PlatformActorId(Guid.NewGuid());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(Command(actor) with { Disciplines = [] }, CancellationToken.None));

        Assert.Equal("practitioner.at_least_one_discipline_required", error.Message);
    }

    [Fact]
    public async Task Activate_KeepsAnExistingProfileAndLetsItKeepItsOwnSlug()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var existing = PractitionerProfile.Create(actor, "Olena Koval");
        await _repository.AddAsync(existing, CancellationToken.None);

        await Handler().HandleAsync(Command(actor, existing.Slug.Value), CancellationToken.None);

        Assert.Same(existing, await _repository.FindByActorAsync(actor, CancellationToken.None));
        Assert.Equal(["Yoga"], existing.Disciplines.Select(d => d.Name));
    }
}
