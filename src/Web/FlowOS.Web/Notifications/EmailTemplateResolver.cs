using Microsoft.Extensions.Localization;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Notifications;

// #1967 — an email needs a subject and a body; a Telegram message needs neither. The template keys are the
// SAME keys (`booking.confirmed`, `collaboration.invited`), so a notification requested once can be delivered
// on whichever channel can actually reach the person.
public interface IEmailTemplateResolver
{
    (string Subject, string Body) Resolve(string templateKey);
}

internal sealed class EmailTemplateResolver : IEmailTemplateResolver
{
    private readonly IStringLocalizer<SharedResource> _localizer;

    public EmailTemplateResolver(IStringLocalizer<SharedResource> localizer) => _localizer = localizer;

    public (string Subject, string Body) Resolve(string templateKey)
    {
        // An unknown key must not send an empty email. It is a programming error, and a blank message in
        // someone's inbox is a worse way to learn about it than a failed notification with a reason.
        var subject = _localizer[$"Email.{templateKey}.Subject"];
        var body = _localizer[$"Email.{templateKey}.Body"];

        return subject.ResourceNotFound || body.ResourceNotFound
            ? throw new InvalidOperationException("notification.email_template_missing")
            : (subject.Value, body.Value);
    }
}
