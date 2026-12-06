// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application;

/// <summary>
/// **The one place a write basis is decided** (A0 note, 4.2; D24-A0-1, D24-A0-2). The basis follows the kinds of the two
/// parties and the two never compete: a person with a person rests on the platform basis only, a space with a person on the
/// tenant basis first and then the teacher basis (DEC-397), a space with a space on nothing. A refusal is <see cref="WriteBasis.None"/> — the conversation stays
/// readable and a new message is refused (D24-Q12). It is asked on EVERY send, whichever side sends, and nothing is cached
/// on the conversation. <c>Conversation.Send</c> cannot ask, and cannot tell a decided basis from a made-up one, so a
/// guard test holds that nothing else in the codebase names <c>WriteBasis.Platform</c> or <c>WriteBasis.Tenant</c>.
/// </summary>
public sealed class WriteBasisPolicy
{
    private readonly IPlatformWriteBasis _platform;
    private readonly ITenantWriteBasis _tenant;
    private readonly IReadOnlyList<ISpaceTeacherWriteBasis> _teachers;
    private readonly IReadOnlyList<ISpaceResponseWriteBasis> _responses;

    // The teacher basis is optional so a host that registers none (and every existing caller) keeps today's answer: a space writes to a CRM client only.
    public WriteBasisPolicy(IPlatformWriteBasis platform, ITenantWriteBasis tenant, IEnumerable<ISpaceTeacherWriteBasis>? teachers = null, IEnumerable<ISpaceResponseWriteBasis>? responses = null)
    {
        _platform = platform;
        _tenant = tenant;
        _teachers = [.. teachers ?? []];
        _responses = [.. responses ?? []];
    }

    public async Task<WriteBasis> DecideAsync(ConversationParty one, ConversationParty other, CancellationToken cancellationToken)
    {
        // DEC-425: «Підтримка FlowOS» — the platform with a person or with a space. Nobody is refused support; the platform with itself is no pair at all.
        if (one.IsPlatform || other.IsPlatform)
            return one.IsPlatform && other.IsPlatform ? WriteBasis.None : WriteBasis.Support;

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
            if (linked)
                return WriteBasis.Tenant;

            // Not a client of the space: a teacher who works with it is the other person a space may write to (DEC-397 item 1). Any one basis is enough.
            foreach (var teacher in _teachers)
            {
                if (await teacher.WorksWithSpaceAsync(new TenantId(space.Id), new PlatformActorId(person.Id), cancellationToken).ConfigureAwait(false))
                    return WriteBasis.Collaboration;
            }

            // A teacher who answered the space's request for a teacher may write to THAT space, and it to them (D52-X63d item 1); no other space opens.
            foreach (var response in _responses)
            {
                if (await response.RespondedToSpaceAsync(new TenantId(space.Id), new PlatformActorId(person.Id), cancellationToken).ConfigureAwait(false))
                    return WriteBasis.RespondedToRequest;
            }

            return WriteBasis.None;
        }

        return WriteBasis.None;
    }
}
