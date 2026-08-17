using System.Net.Mail;
using System.Net.Mime;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Infrastructure;

public sealed class SmtpEmailSenderMessageBuildTests
{
    private static readonly MailAddress To = new("student@example.com");
    private static readonly MailAddress From = new("no-reply@flowos.ua", "FlowOS");

    // Reading the part back is the whole point: a test that only COUNTS the alternate views passes with the
    // plain and HTML bodies swapped, which is precisely the defect the ordering contract exists to prevent.
    private static string ReadContent(AlternateView view)
    {
        view.ContentStream.Position = 0;
        using var reader = new StreamReader(view.ContentStream, leaveOpen: true);
        return reader.ReadToEnd();
    }

    [Fact]
    public void BuildMailMessage_WithoutHtmlBody_SendsSinglePlainTextPart()
    {
        var message = new EmailMessage(To.Address, "Заняття підтверджено", "Ваше заняття підтверджено.");

        using var mail = SmtpEmailSender.BuildMailMessage(message, To, From);

        Assert.Empty(mail.AlternateViews);
        Assert.False(mail.IsBodyHtml);
        Assert.Equal("Ваше заняття підтверджено.", mail.Body);
    }

    [Fact]
    public void BuildMailMessage_WithHtmlBody_OrdersPlainTextBeforeHtml()
    {
        var message = new EmailMessage(To.Address, "Заняття підтверджено", "plain fallback", "<p>rich</p>");

        using var mail = SmtpEmailSender.BuildMailMessage(message, To, From);

        Assert.Equal(2, mail.AlternateViews.Count);

        // RFC 2046 §5.1.4: the client renders the LAST alternative it understands, so HTML must be second.
        Assert.Equal(MediaTypeNames.Text.Plain, mail.AlternateViews[0].ContentType.MediaType);
        Assert.Equal("plain fallback", ReadContent(mail.AlternateViews[0]));

        Assert.Equal(MediaTypeNames.Text.Html, mail.AlternateViews[1].ContentType.MediaType);
        Assert.Equal("<p>rich</p>", ReadContent(mail.AlternateViews[1]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BuildMailMessage_WithBlankHtmlBody_StaysSinglePart(string? htmlBody)
    {
        var message = new EmailMessage(To.Address, "subject", "plain fallback", htmlBody);

        using var mail = SmtpEmailSender.BuildMailMessage(message, To, From);

        Assert.Empty(mail.AlternateViews);
        Assert.Equal("plain fallback", mail.Body);
    }

    // The product's copy is Ukrainian, so an alternative part that silently encodes as ASCII would deliver
    // every body as question marks — and would do it without an error anywhere. Asserting the round-trip is
    // the only thing that tells the two apart.
    [Fact]
    public void BuildMailMessage_PreservesCyrillicInBothAlternatives()
    {
        var message = new EmailMessage(To.Address, "Заняття підтверджено", "Ваше заняття підтверджено.", "<p>Ваше заняття підтверджено.</p>");

        using var mail = SmtpEmailSender.BuildMailMessage(message, To, From);

        Assert.Equal("Ваше заняття підтверджено.", ReadContent(mail.AlternateViews[0]));
        Assert.Equal("<p>Ваше заняття підтверджено.</p>", ReadContent(mail.AlternateViews[1]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BuildMailMessage_WithHtmlBodyButBlankPlainText_Throws(string body)
    {
        var message = new EmailMessage(To.Address, "subject", body, "<p>rich</p>");

        var ex = Assert.Throws<InvalidOperationException>(() => SmtpEmailSender.BuildMailMessage(message, To, From));
        Assert.Equal("notification.email_plaintext_required", ex.Message);
    }

    [Fact]
    public void BuildMailMessage_CarriesEnvelopeFieldsRegardlessOfBodyShape()
    {
        var message = new EmailMessage(To.Address, "Заняття підтверджено", "plain", "<p>rich</p>");

        using var mail = SmtpEmailSender.BuildMailMessage(message, To, From);

        Assert.Equal("Заняття підтверджено", mail.Subject);
        Assert.Equal(From.Address, mail.From!.Address);
        Assert.Equal(To.Address, Assert.Single(mail.To).Address);
    }
}
