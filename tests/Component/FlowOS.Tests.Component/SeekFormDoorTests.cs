// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Account;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class SeekFormDoorTests
{
    [Theory]
    [InlineData("/шукаю", true)]
    [InlineData("/s/demo/шукаю?send=1", true)]
    [InlineData("/p/yana/шукаю", true)]
    [InlineData("/s/%D0%B4/%D1%88%D1%83%D0%BA%D0%B0%D1%8E", true)]
    [InlineData("/me/feed", false)]
    [InlineData("/gift/abc", false)]
    [InlineData("https://evil.example/шукаю", false)]
    [InlineData(null, false)]
    public void IsSeekReturn_RecognisesOnlyTheThreeForms(string? url, bool expected) =>
        Assert.Equal(expected, SeekFormDoor.IsSeekReturn(url));

    [Fact]
    public void ScreenUrl_DropsSend_KeepsTheForm_AndNamesTheStep()
    {
        var url = SeekFormDoor.ScreenUrl("/s/demo/шукаю?what=yoga&send=1", "code", "otp_incorrect", claimLetter: false);

        Assert.StartsWith("/s/demo/шукаю?", url);
        Assert.Contains("what=yoga", url);
        Assert.Contains("phone=code", url);
        Assert.Contains("phoneError=otp_incorrect", url);
        Assert.DoesNotContain("send=", url);
    }

    [Fact]
    public void ScreenUrl_IsNull_ForAClaimLetter_AndForAnotherReturn()
    {
        Assert.Null(SeekFormDoor.ScreenUrl("/шукаю", "code", null, claimLetter: true));
        Assert.Null(SeekFormDoor.ScreenUrl("/me/feed", "code", null, claimLetter: false));
    }
}
