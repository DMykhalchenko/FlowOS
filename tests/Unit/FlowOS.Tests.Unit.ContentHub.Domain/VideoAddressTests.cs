// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

public sealed class VideoAddressTests
{
    private const string YouTube = "https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ";

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", YouTube)]
    [InlineData("https://www.youtube.com/watch?app=desktop&v=dQw4w9WgXcQ&t=90s", YouTube + "?start=90")]
    [InlineData("https://m.youtube.com/watch?v=dQw4w9WgXcQ", YouTube)]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=abc&t=15", YouTube + "?start=15")]
    [InlineData(" youtu.be/dQw4w9WgXcQ ", YouTube)]
    [InlineData("https://youtube.com/shorts/dQw4w9WgXcQ", YouTube)]
    [InlineData("https://www.youtube.com/live/dQw4w9WgXcQ", YouTube)]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ?start=7", YouTube + "?start=7")]
    [InlineData("https://vimeo.com/76979871", "https://player.vimeo.com/video/76979871")]
    [InlineData("https://vimeo.com/76979871/8272103f6e", "https://player.vimeo.com/video/76979871?h=8272103f6e")]
    [InlineData("https://player.vimeo.com/video/76979871?h=8272103f6e", "https://player.vimeo.com/video/76979871?h=8272103f6e")]
    public void TheAddressAPersonCopies_LeadsToThePlayer(string typed, string player)
    {
        Assert.Equal(player, VideoAddress.PlayerOf(typed));
        Assert.Equal(typed, EmbedPayload.Video(typed, null).Url);
    }

    [Theory]
    [InlineData("https://example.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://youtube.com.example.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com@example.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com:8443/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/@flowos")]
    [InlineData("https://www.youtube.com/watch?v=short")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXc%22")]
    [InlineData("https://vimeo.com/channels")]
    [InlineData("https://vimeo.com/76979871/review")]
    [InlineData("javascript://youtu.be/dQw4w9WgXcQ")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/p/olena")]
    public void AnythingElse_IsRefusedWithAReason(string typed)
    {
        Assert.Null(VideoAddress.PlayerOf(typed));
        Assert.Equal("content.block.embed_host_unsupported", Assert.Throws<InvalidOperationException>(() => EmbedPayload.Video(typed, null)).Message);
    }
}
