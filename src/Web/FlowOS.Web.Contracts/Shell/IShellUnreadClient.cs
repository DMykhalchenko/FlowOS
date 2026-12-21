// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Shell;

// The two numbers on the shell's bell and message key. A number that could not be read is null, so a failed read leaves the previous count on screen.
public sealed record ShellUnread(int? Notifications, int? Conversations);

public interface IShellUnreadClient
{
    Task<ShellUnread> UnreadAsync(Guid actorId, IReadOnlyCollection<Guid> spaces, CancellationToken cancellationToken);

    Task MarkNotificationsReadAsync(Guid actorId, CancellationToken cancellationToken);
}
