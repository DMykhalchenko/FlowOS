// SPDX-License-Identifier: Apache-2.0
using Xunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class CheckTeacherSlugHandlerTests
{
    private readonly FakePractitionerProfileRepository _repository = new();

    private CheckTeacherSlugHandler Handler() => new(_repository);

    private async Task TakeAsync(string slug)
    {
        var holder = new PlatformActorId(Guid.NewGuid());
        await new ActivateTeacherHandler(_repository, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new ActivateTeacherCommand(holder, "Holder", [("Yoga", "Movement")], slug, "Київ"), CancellationToken.None);
    }

    private Task<TeacherSlugCheck> CheckAsync(string slug, string city = "Київ") =>
        Handler().HandleAsync(new CheckTeacherSlugQuery(new PlatformActorId(Guid.NewGuid()), slug, city), CancellationToken.None);

    [Fact]
    public async Task Check_IsFreeForAnUnusedAddress()
    {
        var result = await CheckAsync("olena-koval");

        Assert.Equal(TeacherSlugVerdict.Free, result.Verdict);
        Assert.Null(result.Suggestion);
    }

    [Fact]
    public async Task Check_OffersTheCityVariantWhenTaken()
    {
        await TakeAsync("olena-koval");

        var result = await CheckAsync("olena-koval");

        Assert.Equal(TeacherSlugVerdict.Taken, result.Verdict);
        Assert.Equal("olena-koval-kyiv", result.Suggestion);
    }

    [Fact]
    public async Task Check_FallsBackToANumberWhenTheCityVariantIsTakenToo()
    {
        await TakeAsync("olena-koval");
        await TakeAsync("olena-koval-kyiv");

        var result = await CheckAsync("olena-koval");

        Assert.Equal("olena-koval-2", result.Suggestion);
    }

    [Fact]
    public async Task Check_SaysWhichRuleABadShapeBroke()
    {
        var result = await CheckAsync("ok");

        Assert.Equal(TeacherSlugVerdict.Invalid, result.Verdict);
        Assert.Equal("practitioner.slug_length_invalid", result.ErrorKey);
    }

    [Fact]
    public async Task Check_RefusesAReservedWordAsInvalidNotTaken()
    {
        var result = await CheckAsync("settings");

        Assert.Equal(TeacherSlugVerdict.Invalid, result.Verdict);
        Assert.Equal("practitioner.slug_reserved", result.ErrorKey);
    }

    [Fact]
    public async Task Check_TreatsThePersonsOwnAddressAsFree()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        await new ActivateTeacherHandler(_repository, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new ActivateTeacherCommand(actor, "Olena Koval", [("Yoga", "Movement")], "olena-koval", "Київ"), CancellationToken.None);

        var result = await Handler().HandleAsync(new CheckTeacherSlugQuery(actor, "olena-koval", "Київ"), CancellationToken.None);

        Assert.Equal(TeacherSlugVerdict.Free, result.Verdict);
    }
}
