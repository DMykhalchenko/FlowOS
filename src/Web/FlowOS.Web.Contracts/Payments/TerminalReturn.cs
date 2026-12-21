// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Payments;

// What the terminal's return page may say about one attempt. ReadAsPayee — the viewer is the practitioner the money is owed to, not a host of the studio.
public sealed record TerminalReturnView(string Status, bool IsRefund, bool ReadAsPayee);

public interface ITerminalReturnClient
{
    // Null — there is no such attempt, or it is not this person's money; the two are not told apart.
    Task<TerminalReturnView?> ReadAsync(TenantId? signedInStudio, Guid paymentId, PlatformActorId actor, CancellationToken cancellationToken);
}
