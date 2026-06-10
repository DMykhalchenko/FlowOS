namespace FlowOS.Tools.GitHub.Notifications;

/// <summary>Maps to libnotify urgency on Linux; failures should read louder than routine success.</summary>
internal enum NotificationUrgency
{
    Normal,
    Critical,
}
