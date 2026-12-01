namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

public sealed class JpegSizeTests
{
    // SOI, an APP0 segment of 4 bytes, then SOF0: length 11, precision 8, height 1688, width 780, one component.
    private static readonly byte[] Frame =
    [
        0xFF, 0xD8,
        0xFF, 0xE0, 0x00, 0x04, 0x4A, 0x46,
        0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x06, 0x98, 0x03, 0x0C, 0x01, 0x01, 0x11, 0x00,
    ];

    [Fact]
    public void ReadsTheSizeFromTheStartOfFrame_AfterOtherSegments() => Assert.Equal((780, 1688), JpegSize.Read(Frame));

    [Fact]
    public void AHuffmanTable_IsNotReadAsAStartOfFrame()
    {
        byte[] withTable = [0xFF, 0xD8, 0xFF, 0xC4, 0x00, 0x04, 0x00, 0x00, .. Frame.AsSpan(2)];

        Assert.Equal((780, 1688), JpegSize.Read(withTable));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x04, 0x00, 0x00 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x06 })]
    public void WhatHoldsNoSize_AnswersNone(byte[] data) => Assert.Null(JpegSize.Read(data));
}
