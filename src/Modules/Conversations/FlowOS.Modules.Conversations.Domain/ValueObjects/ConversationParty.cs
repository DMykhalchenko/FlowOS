// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// One side of a conversation: a person (<see cref="PlatformActorId"/>) or a space (<see cref="TenantId"/>). The same
/// shape as <c>SlotOwner</c> (Scheduling), <c>SubscriptionSubject</c> (Platform) and <c>ConnectionOwner</c> (Payments)
/// — deliberately: one conversation has a person on one side and may have a space on the other, so no single scope
/// marker can describe it (ADR-0025 item 2, DEC-262 item 9). It lives in this module, not in the kernel: since
/// D24-A0-1 the two write-basis contracts take plain actor and tenant ids and no contract has to name it.
/// </summary>
public readonly record struct ConversationParty(ConversationPartyKind Kind, Guid Id)
{
    public static ConversationParty Person(PlatformActorId actor) => new(ConversationPartyKind.Person, actor.Value);

    public static ConversationParty Space(TenantId tenant) => new(ConversationPartyKind.Space, tenant.Value);

    public bool IsPerson => Kind == ConversationPartyKind.Person;

    public bool IsSpace => Kind == ConversationPartyKind.Space;

    public bool IsPlatform => Kind == ConversationPartyKind.Platform;

    /// <summary>The one id of the platform party (DEC-425). A constant, not a tenant and not a person: the platform is not a row anywhere.</summary>
    public static readonly Guid PlatformId = new("f10a05ff-0000-4000-8000-000000000001");

    /// <summary>The platform as the other side of «Підтримка FlowOS» (DEC-425, D52-X28). A message on its behalf is written by an operator, who is stored as the author.</summary>
    public static ConversationParty Platform => new(ConversationPartyKind.Platform, PlatformId);

    /// <summary>The canonical order of a pair: by kind, then by id — so «A with B» and «B with A» are one pair. Not <c>IComparable</c> on purpose: nothing else orders parties.</summary>
    public int CompareTo(ConversationParty other)
    {
        var byKind = Kind.CompareTo(other.Kind);
        return byKind != 0 ? byKind : Id.CompareTo(other.Id);
    }

    public override string ToString() => $"{Kind}:{Id}";
}
