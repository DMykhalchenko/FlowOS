// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application;

/// <summary>
/// **The one place a write basis is decided** (A0 note, 4.2; D24-A0-1, D24-A0-2). The basis follows the kinds of the two
/// parties and the two never compete: a person with a person rests on the platform basis only, a space with a person on the
/// tenant basis only, a space with a space on nothing. A refusal is <see cref="WriteBasis.None"/> — the conversation stays
/// readable and a new message is refused (D24-Q12). It is asked on EVERY send, whichever side sends, and nothing is cached
/// on the conversation. <c>Conversation.Send</c> cannot ask, and cannot tell a decided basis from a made-up one, so a
/// guard test holds that nothing else in the codebase names <c>WriteBasis.Platform</c> or <c>WriteBasis.Tenant</c>.
/// </summary>
public sealed class WriteBasisPolicy
{
    private readonly IPlatformWriteBasis _platform;
    private readonly ITenantWriteBasis _tenant;

    public WriteBasisPolicy(IPlatformWriteBasis platform, ITenantWriteBasis tenant)
    {
        _platform = platform;
        _tenant = tenant;
    }

    public async Task<WriteBasis> DecideAsync(ConversationParty one, ConversationParty other, CancellationToken cancellationToken)
    {
        if (one.IsPerson && other.IsPerson)
        {
            var channel = await _platform
                .GetAsync(new PlatformActorId(one.Id), new PlatformActorId(other.Id), cancellationToken)
                .ConfigureAwait(false);
            return channel == ChannelState.Open ? WriteBasis.Platform : WriteBasis.None;
        }

        if (one.IsSpace != other.IsSpace)
        {
            var (space, person) = one.IsSpace ? (one, other) : (other, one);
            var linked = await _tenant
                .IsLinkedClientAsync(new TenantId(space.Id), new PlatformActorId(person.Id), cancellationToken)
                .ConfigureAwait(false);
            return linked ? WriteBasis.Tenant : WriteBasis.None;
        }

        return WriteBasis.None;
    }
}
