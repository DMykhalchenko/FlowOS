// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>A visitor booked or asked to buy. What becomes of it is asked later (<see cref="IAdsConversionFacts"/>).</summary>
public sealed record RecordAdsConversionCommand(AdsRecipient Recipient, Guid VisitorKey, AdsConversionKind Kind, Guid SubjectId);

/// <summary>Keeps it only for a visitor whose permission to THIS recipient is in force (DEC-456, rules 1 and 3).</summary>
public sealed class RecordAdsConversionHandler(
    IAdClickPermissionRepository permissions,
    IPendingAdsConversionRepository pending,
    TimeProvider clock)
{
    public async Task HandleAsync(RecordAdsConversionCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var permission = await permissions.FindAsync(command.Recipient, command.VisitorKey, cancellationToken).ConfigureAwait(false);
        if (permission is null || !permission.IsCurrent(now))
            return;

        PendingAdsConversion conversion = command.Recipient switch
        {
            AdsRecipient.Space space => SpacePendingAdsConversion.Of(space.TenantId, command.VisitorKey, command.Kind, command.SubjectId, now),
            AdsRecipient.Teacher teacher => TeacherPendingAdsConversion.Of(teacher.ActorId, command.VisitorKey, command.Kind, command.SubjectId, now),
            _ => throw new ArgumentOutOfRangeException(nameof(command)),
        };
        await pending.RecordAsync(conversion, cancellationToken).ConfigureAwait(false);
    }
}
