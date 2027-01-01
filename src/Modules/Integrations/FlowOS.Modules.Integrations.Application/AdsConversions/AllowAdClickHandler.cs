// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>
/// Stores the permission, only for a recipient whose connection is on (DEC-456, rule 2): a connection switched off between the
/// visit and the booking leaves nothing behind.
/// </summary>
public sealed class AllowAdClickHandler(
    IAdsConversionConnectionRepository connections,
    IAdClickPermissionRepository permissions,
    TimeProvider clock)
{
    public async Task HandleAsync(AllowAdClickCommand command, CancellationToken cancellationToken)
    {
        if (!await connections.IsOnAsync(command.Recipient, cancellationToken).ConfigureAwait(false))
            return;

        var now = clock.GetUtcNow();
        var clickMark = MetaClickMark.FromClick(command.ClickId, now);

        if (await permissions.FindAsync(command.Recipient, command.VisitorKey, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            existing.Give(clickMark, command.UserAgent, now);
        }
        else
        {
            AdClickPermission permission = command.Recipient switch
            {
                AdsRecipient.Space space => SpaceAdClickPermission.Of(space.TenantId, command.VisitorKey),
                AdsRecipient.Teacher teacher => TeacherAdClickPermission.Of(teacher.ActorId, command.VisitorKey),
                _ => throw new ArgumentOutOfRangeException(nameof(command)),
            };
            permission.Give(clickMark, command.UserAgent, now);
            permissions.Add(permission);
        }

        await permissions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
