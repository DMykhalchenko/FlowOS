using FlowOS.Modules.Platform.Application.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class SmsTemplatesTests
{
    [Fact]
    public void Code_CarriesTheRatifiedTextAndTheAutofillLine() =>
        Assert.Equal("FlowOS: код 482917. Нікому не кажіть.\n@flowos.in.ua #482917", SmsTemplates.Code("482917", "flowos.in.ua"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Code_LeavesTheAutofillLineOut_WhenThereIsNoSignInDomain(string? domain) =>
        Assert.Equal("FlowOS: код 482917. Нікому не кажіть.", SmsTemplates.Code("482917", domain));

    [Fact]
    public void PaidBookingLink_NamesNothingButTheLink()
    {
        var text = SmsTemplates.PaidBookingLink("https://flowos.in.ua/b/abc123");

        Assert.EndsWith("https://flowos.in.ua/b/abc123", text);
        Assert.DoesNotContain("₴", text);
    }

    [Fact]
    public async Task TheHandlersCodeSms_UsesTheSignInDomainOfThePort()
    {
        var repository = new FakePhoneVerificationCodeRepository();
        var sender = new FakeSmsSender();
        var handler = new SendPhoneVerificationCodeHandler(repository, sender, null, new FixedDomain("flowos.in.ua"));

        await handler.HandleAsync(new SendPhoneVerificationCodeCommand("+380671234567", FlowOS.Modules.Platform.Domain.Identity.PhoneOtpPurpose.PhoneOwnership), CancellationToken.None);

        var code = Assert.Single(repository.Stored).Code;
        Assert.Equal($"FlowOS: код {code}. Нікому не кажіть.\n@flowos.in.ua #{code}", Assert.Single(sender.Sent).Text);
    }

    private sealed class FixedDomain(string domain) : ISmsAutofillDomain
    {
        public string? Domain => domain;
    }
}
