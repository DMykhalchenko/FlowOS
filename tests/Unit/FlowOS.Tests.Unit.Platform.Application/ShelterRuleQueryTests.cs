using FlowOS.BuildingBlocks.Application.Places;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Platform.Infrastructure.Places;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7347 / DEC-359 — Scheduling reads the rule of a place through the BuildingBlocks contract; the rule stays in the place's shelter amenity.
public sealed class ShelterRuleQueryTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static ShelterRuleQuery QueryFor(params PlaceAmenity[] amenities)
    {
        var place = PlaceCharacteristics.Create(Tenant);
        place.SetAmenities(amenities, [], "test", DateTimeOffset.UnixEpoch);
        var repository = Substitute.For<IPlaceCharacteristicsRepository>();
        repository.FindAsync(Tenant, Arg.Any<CancellationToken>()).Returns(place);
        return new ShelterRuleQuery(repository);
    }

    [Fact]
    public async Task ADeclaredShelter_AnswersItsRuleAndThreshold()
    {
        var rule = await QueryFor(PlaceAmenity.Shelter(PlaceAmenity.ShelterKey, "Підвал", 5)).FindAsync(Tenant, CancellationToken.None);

        Assert.Equal(new ShelterRule(ShelterRuleOutcome.PauseAndShelter, 45), rule);
    }

    [Fact]
    public async Task ARuleOtherThanPause_CarriesNoThreshold()
    {
        var rule = await QueryFor(PlaceAmenity.Shelter(PlaceAmenity.ShelterKey, "Підвал", 5, ShelterAlarmOutcome.Cancel)).FindAsync(Tenant, CancellationToken.None);

        Assert.Equal(new ShelterRule(ShelterRuleOutcome.Cancel, null), rule);
    }

    [Fact]
    public async Task APlaceWithNoShelter_AnswersNull()
    {
        Assert.Null(await QueryFor().FindAsync(Tenant, CancellationToken.None));
    }

    [Fact]
    public async Task ATenantWithNoPlace_AnswersNull()
    {
        var repository = Substitute.For<IPlaceCharacteristicsRepository>();

        Assert.Null(await new ShelterRuleQuery(repository).FindAsync(Tenant, CancellationToken.None));
    }

    [Fact]
    public void AClassWithNoStudio_RunsByPauseAndShelter_For45Minutes()
    {
        var query = new ShelterRuleQuery(Substitute.For<IPlaceCharacteristicsRepository>());

        Assert.Equal(new ShelterRule(ShelterRuleOutcome.PauseAndShelter, 45), query.DefaultForStudioLessClass);
    }
}
