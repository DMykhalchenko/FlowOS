using FlowOS.BuildingBlocks.Domain.Media;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class MediaRefTests
{
    [Fact]
    public void From_WrapsTheOpaqueKey()
    {
        Assert.Equal("abc123", MediaRef.From("abc123").Key);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void From_RejectsEmptyKey(string? key)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MediaRef.From(key!));
        Assert.Equal("media.ref_key_required", ex.Message);
    }

    [Fact]
    public void IsEmpty_TrueForDefault()
    {
        Assert.True(default(MediaRef).IsEmpty);
    }

    [Fact]
    public void IsEmpty_FalseForWrappedKey()
    {
        Assert.False(MediaRef.From("k").IsEmpty);
    }

    [Fact]
    public void ToString_ReturnsKey()
    {
        Assert.Equal("opaque-key", MediaRef.From("opaque-key").ToString());
    }

    [Fact]
    public void Equality_IsByValue()
    {
        Assert.Equal(MediaRef.From("same"), MediaRef.From("same"));
        Assert.NotEqual(MediaRef.From("a"), MediaRef.From("b"));
    }
}
