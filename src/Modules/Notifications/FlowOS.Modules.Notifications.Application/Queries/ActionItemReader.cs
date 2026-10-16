// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Modules.Notifications.Application.Queries;

// WHO the reader is, as far as items go (D24-Q9a, Q14, DEC-361 item 5): the person's own refs (the actor and one
// client ref per CRM client linked to them — the personal-inbox rule of #2673, no tenant claim) plus the spaces the
// person ACTS in. A space is not trusted because the caller named it: each is checked ONCE per request through the
// people-of-a-space contract, and an item addressed to a space the reader is no longer in is simply not returned.
public sealed record ActionItemReader(
    PlatformActorId Actor, IReadOnlyCollection<string> PersonalRefs, IReadOnlyCollection<TenantId> Spaces);

// The one place a reader's refs are resolved, so the list and the badge count cannot differ (D24-Q14).
public sealed class ActionItemAudience
{
    private readonly ISpaceAuthority _spaces;

    public ActionItemAudience(ISpaceAuthority spaces) => _spaces = spaces;

    public async Task<IReadOnlyList<string>> RefsAsync(ActionItemReader reader, CancellationToken cancellationToken)
    {
        var refs = new List<string>(reader.PersonalRefs);

        foreach (var space in reader.Spaces.Distinct())
        {
            if (await _spaces.IsOwnerOrAdminAsync(reader.Actor, space, cancellationToken).ConfigureAwait(false))
                refs.Add(ActionItemRecipient.ForSpace(space).Value);
        }

        return refs;
    }
}
