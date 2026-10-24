using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class PublicPractitionerProfileDtoTests
{
    private static PractitionerProfile AProfile() => PractitionerProfile.Create(PlatformActorId.New(), "Maria Bondar");

    [Fact]
    public void From_CarriesTheSelfDeclaredCityAndYear()
    {
        var profile = AProfile();
        profile.SetLocation(new Location("Kyiv"));
        profile.SetPracticeSince(2012, new DateTimeOffset(2026, 10, 23, 0, 0, 0, TimeSpan.Zero));

        var dto = PublicPractitionerProfileDto.From(profile);

        Assert.Equal("Kyiv", dto.City);
        Assert.Equal(2012, dto.PracticeSinceYear);
        Assert.Equal(14, dto.YearsOfPractice(2026));
    }

    [Fact]
    public void From_LeavesUnsaidFactsNull()
    {
        var dto = PublicPractitionerProfileDto.From(AProfile());

        Assert.Null(dto.City);
        Assert.Null(dto.PracticeSinceYear);
        Assert.Null(dto.YearsOfPractice(2026));
        Assert.Equal(0, dto.FollowerCount);
    }

    [Fact]
    public void YearsOfPractice_IsZeroInTheStartYear()
    {
        var profile = AProfile();
        profile.SetPracticeSince(2026, new DateTimeOffset(2026, 10, 23, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(0, PublicPractitionerProfileDto.From(profile).YearsOfPractice(2026));
    }

    [Fact]
    public void From_CarriesTheChosenDefaultGalleryPhoto()
    {
        var profile = AProfile();
        var first = MediaRef.From("p.first");
        var chosen = MediaRef.From("p.chosen");
        profile.AddGalleryItem(first);
        profile.AddGalleryItem(chosen);
        profile.SetDefaultGalleryItem(chosen);

        var dto = PublicPractitionerProfileDto.From(profile);

        Assert.Equal("p.chosen", dto.DefaultGalleryRef);
        Assert.Equal(["p.first", "p.chosen"], dto.GalleryRefs);
    }

    [Fact]
    public void From_LeavesTheDefaultGalleryPhotoNull_WhenNoneIsChosen()
    {
        var profile = AProfile();
        profile.AddGalleryItem(MediaRef.From("p.first"));

        Assert.Null(PublicPractitionerProfileDto.From(profile).DefaultGalleryRef);
    }
}
