// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using Xunit;
using FlowOS.Modules.Telegram.Infrastructure;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramButtonTests
{
    [Fact]
    public void ACallbackButton_CarriesItsDataAndNoLink()
    {
        var button = TelegramButton.Callback("telegram.button.yes", "booking:cancel_yes:abc");

        Assert.Equal("booking:cancel_yes:abc", button.CallbackData);
        Assert.Null(button.Url);
    }

    [Fact]
    public void ALinkButton_CarriesItsAddressAndNoCallback()
    {
        var button = TelegramButton.Link("telegram.button.route", "https://maps.example.com/route?q=1");

        Assert.Equal("https://maps.example.com/route?q=1", button.Url);
        Assert.Null(button.CallbackData);
    }

    [Theory]
    [InlineData("not a link")]
    [InlineData("javascript:alert(1)")]
    [InlineData("tg://resolve?domain=x")]
    [InlineData("")]
    public void ALinkButton_RefusesAnythingButAWebAddress(string url)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TelegramButton.Link("telegram.button.route", url));

        Assert.Equal("telegram.button_unreadable", ex.Message);
    }

    [Fact]
    public void ACallback_LongerThanTelegramAllows_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => TelegramButton.Callback("telegram.button.yes", new string('x', TelegramButton.MaxCallbackBytes + 1)));

        Assert.Equal("telegram.button_callback_too_long", ex.Message);
    }

    [Fact]
    public void ACallback_IsMeasuredInBytes_NotCharacters()
    {
        // 33 two-byte letters are 66 bytes: under 64 characters, over 64 bytes.
        var ex = Assert.Throws<InvalidOperationException>(() => TelegramButton.Callback("telegram.button.yes", new string('я', 33)));

        Assert.Equal("telegram.button_callback_too_long", ex.Message);
    }

    [Fact]
    public void ThreeButtons_AreRefused_TwoAreNot()
    {
        var one = TelegramButton.Callback("a", "a:1");
        var two = TelegramButton.Callback("b", "b:1");

        TelegramButton.EnsureWithinLimit([one, two]);
        TelegramButton.EnsureWithinLimit(null);
        var ex = Assert.Throws<InvalidOperationException>(() => TelegramButton.EnsureWithinLimit([one, two, one]));
        Assert.Equal("telegram.too_many_buttons", ex.Message);
    }

    [Fact]
    public void TheRow_HasTheButtonsInOrder_WithTheirLabelsAndTheirKind()
    {
        var markup = InlineButtonRow.Build(
            [TelegramButton.Callback("k.yes", "booking:cancel_yes:abc"), TelegramButton.Link("k.route", "https://maps.example.com/")],
            key => key == "k.yes" ? "Yes" : "Route");

        var row = Assert.Single(markup!.InlineKeyboard).ToArray();
        Assert.Equal(["Yes", "Route"], row.Select(b => b.Text));
        Assert.Equal("booking:cancel_yes:abc", row[0].CallbackData);
        Assert.Equal("https://maps.example.com/", row[1].Url);
    }

    [Fact]
    public void NoButtons_NoMarkup()
    {
        Assert.Null(InlineButtonRow.Build(null, _ => "x"));
        Assert.Null(InlineButtonRow.Build([], _ => "x"));
    }

    [Fact]
    public void AButtonWithNoLabelText_MakesNoMarkup_SoItIsNotSentWithoutWords()
    {
        var markup = InlineButtonRow.Build([TelegramButton.Callback("k.missing", "a:1")], _ => null);

        Assert.Null(markup);
    }
}
