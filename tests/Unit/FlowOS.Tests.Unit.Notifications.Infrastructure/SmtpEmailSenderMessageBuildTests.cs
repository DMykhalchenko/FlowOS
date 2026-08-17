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

    // #4142 — the ВІДМОВА letter's postscript asks the reader to answer it, and the From is `no-reply@`.
    // Both directions, in both body shapes: a single-part message returns early, so a Reply-To added after
    // that branch would be present on HTML mail and silently absent on plain text.
    [Theory]
    [InlineData(null)]
    [InlineData("<p>rich</p>")]
    public void BuildMailMessage_WithReplyTo_CarriesTheHeader(string? htmlBody)
    {
        var message = new EmailMessage(To.Address, "subject", "plain", htmlBody, "hello@flowos.ua");

        using var mail = SmtpEmailSender.BuildMailMessage(message, To, From);

        Assert.Equal("hello@flowos.ua", Assert.Single(mail.ReplyToList).Address);
        Assert.Equal(From.Address, mail.From!.Address);
    }

    // The control: unset means NO header, never one fabricated from the From. Without this, the assertion
    // above passes for a sender that always adds a Reply-To.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BuildMailMessage_WithoutReplyTo_AddsNoHeader(string? replyTo)
    {
        var message = new EmailMessage(To.Address, "subject", "plain", "<p>rich</p>", replyTo);

        using var mail = SmtpEmailSender.BuildMailMessage(message, To, From);

        Assert.Empty(mail.ReplyToList);
    }

    // A malformed configured address fails by NAME rather than by dropping the header: the header is what
    // makes an asked-for reply reachable, so a silent drop ships the promise without the mailbox.
    //
    // The comma case is here because `MailAddress.TryCreate` does NOT answer it the same way everywhere —
    // rejected on one host, accepted on a build node, which is how #4142 went red in CI while green
    // locally. One address is what this field means, and the refusal is ours rather than the runtime's.
    [Theory]
    [InlineData("not-an-address")]
    [InlineData("a@b.c, d@e.f")]
    [InlineData("a@b.c; d@e.f")]
    public void BuildMailMessage_WithMalformedReplyTo_ThrowsTheNamedError(string replyTo)
    {
        var message = new EmailMessage(To.Address, "subject", "plain", "<p>rich</p>", replyTo);

        var ex = Assert.Throws<InvalidOperationException>(() => SmtpEmailSender.BuildMailMessage(message, To, From));
        Assert.Equal("notification.email_reply_to_invalid", ex.Message);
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
