// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Conversations;
using FlowOS.Web.Notifications;

namespace FlowOS.Web.Shell;

internal sealed class ShellUnreadClient(IPersonalNotificationsClient notifications, IConversationsClient conversations) : IShellUnreadClient
{
    public async Task<ShellUnread> UnreadAsync(Guid actorId, IReadOnlyCollection<Guid> spaces, CancellationToken cancellationToken)
    {
        int? bell = null;
        int? messages = null;
        try
        {
            var result = await notifications.GetMyUnreadCountAsync(actorId, cancellationToken);
            if (result.Kind == NotificationsAdminResultKind.Success)
                bell = result.Value;
        }
        catch { }

        try
        {
            var result = await conversations.UnreadAsync(actorId, spaces, cancellationToken);
            if (result.Kind == ConversationsResultKind.Success)
                messages = result.Value;
        }
        catch { }

        return new ShellUnread(bell, messages);
    }

    public async Task MarkNotificationsReadAsync(Guid actorId, CancellationToken cancellationToken) =>
        await notifications.MarkMyNotificationsReadAsync(actorId, cancellationToken);
}
