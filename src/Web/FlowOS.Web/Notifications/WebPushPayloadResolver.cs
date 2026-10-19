// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Notifications;

// Turns a NotificationRequest into the minimum a push carries (DEC-264 D22-P4): a title, a line of what happened, a link, and a tag. It reuses
// the shared template registry (IEmailTemplateResolver — the template keys are shared across channels) for the title and the line, so a push
// never invents its own wording. It adds NO person's name: the title and the body come from the template's own parameters (the class title,
// what happened), never from a recipient list.
public interface IWebPushPayloadResolver
{
    WebPushPayload Resolve(NotificationRequest notification);
}

internal sealed class WebPushPayloadResolver : IWebPushPayloadResolver
{
    private const string DefaultRoute = "/me/feed";

    private readonly IEmailTemplateResolver _templates;

    public WebPushPayloadResolver(IEmailTemplateResolver templates) => _templates = templates;

    public WebPushPayload Resolve(NotificationRequest notification)
    {
        using var culture = NotificationCulture.Render();

        var (title, body) = _templates.Resolve(notification.TemplateKey, notification.Parameters);

        var url = notification.Parameters.TryGetValue(NotificationParameterKeys.TargetRoute, out var route) && !string.IsNullOrWhiteSpace(route)
            ? route
            : DefaultRoute;

        // The tag is the ActionItemId when the handler carried one, else the correlation key — either way one tag per fact, so a newer push
        // about the same thing replaces the old (D22-P4).
        var tag = notification.Parameters.TryGetValue(NotificationParameterKeys.ActionItemTag, out var actionTag) && !string.IsNullOrWhiteSpace(actionTag)
            ? actionTag
            : notification.CorrelationKey;

        return new WebPushPayload(title, body, url, tag);
    }
}
