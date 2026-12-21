// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications;

// The one question the shell's event sound asks of the notifications side (D52-X32): is it inside the person's own quiet-hours window at this moment? A person who never set a window, or a window that cannot be read, is not quiet.
public interface IEventSoundQuietHours
{
    Task<bool> IsQuietAsync(Guid actorId, DateTimeOffset now, CancellationToken cancellationToken);
}
