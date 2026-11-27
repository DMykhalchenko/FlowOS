// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Conversations.Application;

/// <summary>
/// The name an operator is shown by in «Підтримка FlowOS» (DEC-425): the FIRST name from their profile and nothing else — never a surname, a contact or the id, which a
/// person on the other side must not see. Conversations knows ids and not names, so the composition root fills it from the profiles. Null when the operator has no
/// profile name; the screen then shows the platform's name alone.
/// </summary>
public interface ISupportOperatorNameReader
{
    Task<string?> ReadFirstNameAsync(PlatformActorId @operator, CancellationToken cancellationToken);
}
