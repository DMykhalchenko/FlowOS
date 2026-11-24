// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class PractitionerCoverFocusTests
{
    private static readonly PlatformActorId ActorId = PlatformActorId.New();

    private static MediaRef Photo() => MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}");

    [Fact]
    public void ANewProfile_HasTheFocusAtTheCentre()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");

        Assert.Equal(CoverFocus.Center, profile.CoverFocus);
    }

    [Fact]
    public void SetCoverFocus_StoresThePoint()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        profile.AddGalleryItem(Photo());

        profile.SetCoverFocus(CoverFocus.From(0.25, 0.8));

        Assert.Equal(0.25, profile.CoverFocusX);
        Assert.Equal(0.8, profile.CoverFocusY);
    }

    [Fact]
    public void SetCoverFocus_WithNoPhoto_Throws()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");

        var ex = Assert.Throws<InvalidOperationException>(() => profile.SetCoverFocus(CoverFocus.From(0.1, 0.1)));

        Assert.Equal("practitioner.cover_focus_no_cover", ex.Message);
    }

    [Fact]
    public void ReorderGallery_ANewFirstPhoto_StartsAtTheCentre()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var a = Photo();
        var b = Photo();
        profile.AddGalleryItem(a);
        profile.AddGalleryItem(b);
        profile.SetCoverFocus(CoverFocus.From(0.1, 0.9));

        profile.ReorderGallery([b, a]);

        Assert.Equal(CoverFocus.Center, profile.CoverFocus);
    }

    [Fact]
    public void ReorderGallery_TheSameFirstPhoto_KeepsItsPoint()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var a = Photo();
        var b = Photo();
        var c = Photo();
        profile.AddGalleryItem(a);
        profile.AddGalleryItem(b);
        profile.AddGalleryItem(c);
        profile.SetCoverFocus(CoverFocus.From(0.1, 0.9));

        profile.ReorderGallery([a, c, b]);

        Assert.Equal(CoverFocus.From(0.1, 0.9), profile.CoverFocus);
    }

    [Fact]
    public void RemoveGalleryItem_TheCover_GivesTheNextPhotoTheCentre_AndAnotherPhotoKeepsThePoint()
    {
        var profile = PractitionerProfile.Create(ActorId, "Olena");
        var a = Photo();
        var b = Photo();
        var c = Photo();
        profile.AddGalleryItem(a);
        profile.AddGalleryItem(b);
        profile.AddGalleryItem(c);
        profile.SetCoverFocus(CoverFocus.From(0.1, 0.9));

        profile.RemoveGalleryItem(c);
        Assert.Equal(CoverFocus.From(0.1, 0.9), profile.CoverFocus);

        profile.RemoveGalleryItem(a);
        Assert.Equal(CoverFocus.Center, profile.CoverFocus);
    }
}
