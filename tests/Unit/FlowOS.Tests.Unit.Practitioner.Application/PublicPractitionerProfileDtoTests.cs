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

    // D52-P7: the gallery goes out in its own order, the first photo being the cover; there is no separate «chosen» photo.
    [Fact]
    public void From_CarriesTheGalleryInItsOrder()
    {
        var profile = AProfile();
        profile.AddGalleryItem(MediaRef.From("p.first"));
        profile.AddGalleryItem(MediaRef.From("p.second"));
        profile.ReorderGallery([MediaRef.From("p.second"), MediaRef.From("p.first")]);

        Assert.Equal(["p.second", "p.first"], PublicPractitionerProfileDto.From(profile).GalleryRefs);
    }
}
