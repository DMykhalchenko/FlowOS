using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Component;

// Seed studio images (teacher avatars + hall photos). The seed must degrade gracefully when the assets
// aren't shipped (a deploy without them → no image, never a crash).
public sealed class SeedImagesTests
{
    [Fact]
    public void AssetLists_AreNonEmpty()
    {
        Assert.NotEmpty(SeedImages.TeacherAvatars);
        Assert.NotEmpty(SeedImages.HallPhotos);
    }

    [Fact]
    public void Read_MissingAsset_ReturnsNull_NotACrash()
    {
        Assert.Null(SeedImages.Read("does-not-exist.jpg"));
    }
}
