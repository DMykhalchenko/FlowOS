using FlowOS.Media;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class MediaUploadPolicyTests
{
    private static MediaUploadPolicy Policy() => new()
    {
        MaxSizeBytes = 1_000,
        AllowedContentTypes = ["image/png", "image/jpeg"],
    };

    [Fact]
    public void Validate_AcceptsAllowedTypeWithinSize()
    {
        Policy().Validate("image/png", 500);
    }

    [Fact]
    public void Validate_IsCaseInsensitiveOnContentType()
    {
        Policy().Validate("IMAGE/PNG", 500);
    }

    [Fact]
    public void Validate_RejectsEmptyUpload()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Policy().Validate("image/png", 0));
        Assert.Equal("media.upload_empty", ex.Message);
    }

    [Fact]
    public void Validate_RejectsOversize()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Policy().Validate("image/png", 1_001));
        Assert.Equal("media.upload_too_large", ex.Message);
    }

    [Fact]
    public void Validate_RejectsDisallowedContentType()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Policy().Validate("application/pdf", 500));
        Assert.Equal("media.content_type_not_allowed", ex.Message);
    }
}
