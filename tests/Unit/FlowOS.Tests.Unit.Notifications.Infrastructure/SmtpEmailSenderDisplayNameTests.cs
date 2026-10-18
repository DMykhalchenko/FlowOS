// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Infrastructure;

// D42-K-E2 / DEC-366 — a message sent in someone's name carries that name as the From DISPLAY name; any other message keeps the platform's.
// The name is user-entered data headed for a header: control characters never reach it.
public sealed class SmtpEmailSenderDisplayNameTests
{
    private static readonly EmailOptions Options = new() { FromName = "FlowOS" };

    private static EmailMessage With(string? fromName) => new("to@example.com", "Subject", "Body", FromName: fromName);

    [Fact]
    public void WithoutAFromName_ThePlatformsNameIsKept()
        => Assert.Equal("FlowOS", SmtpEmailSender.DisplayNameFor(With(null), Options));

    [Fact]
    public void WithAFromName_ItReplacesThePlatformsName()
        => Assert.Equal("Олена Марчук через FlowOS", SmtpEmailSender.DisplayNameFor(With("Олена Марчук через FlowOS"), Options));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n")]
    public void ABlankOrControlOnlyName_FallsBackToThePlatformsName(string name)
        => Assert.Equal("FlowOS", SmtpEmailSender.DisplayNameFor(With(name), Options));

    [Fact]
    public void ControlCharactersAreRemoved_SoANameCannotInjectAHeader()
    {
        var name = SmtpEmailSender.DisplayNameFor(With("Олена\r\nBcc: x@example.com через FlowOS"), Options);

        Assert.DoesNotContain('\r', name);
        Assert.DoesNotContain('\n', name);
    }

    [Theory]
    [InlineData("Олена\u202EМарчук через FlowOS")]
    [InlineData("\u2066Олена\u2069 через FlowOS")]
    public void BidirectionalControlsAreRemoved_SoANameCannotBeVisuallyReordered(string name)
    {
        var cleaned = SmtpEmailSender.DisplayNameFor(With(name), Options);

        Assert.DoesNotContain(cleaned, c => c is '\u202E' or '\u2066' or '\u2069');
        Assert.Contains("Олена", cleaned);
    }

    [Fact]
    public void ANameOfOnlyBidirectionalControls_FallsBackToThePlatformsName()
        => Assert.Equal("FlowOS", SmtpEmailSender.DisplayNameFor(With("\u202E\u202C"), Options));

    [Fact]
    public void TheFromAddressStaysThePlatformsWhateverTheName()
    {
        using var mail = SmtpEmailSender.BuildMailMessage(
            With("Олена через FlowOS"), new System.Net.Mail.MailAddress("to@example.com"),
            new System.Net.Mail.MailAddress("no-reply@flowos.ua", SmtpEmailSender.DisplayNameFor(With("Олена через FlowOS"), Options)));

        Assert.Equal("no-reply@flowos.ua", mail.From!.Address);
        Assert.Equal("Олена через FlowOS", mail.From.DisplayName);
    }
}
