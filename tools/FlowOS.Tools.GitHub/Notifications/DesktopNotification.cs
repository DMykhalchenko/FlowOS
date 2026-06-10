namespace FlowOS.Tools.GitHub.Notifications;

/// <summary>A single desktop notification: a short title, a one-line body, and an urgency.</summary>
internal sealed record DesktopNotification(string Title, string Body, NotificationUrgency Urgency = NotificationUrgency.Normal);
