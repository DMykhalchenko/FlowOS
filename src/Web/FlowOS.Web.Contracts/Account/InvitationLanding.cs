// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

/// <summary>What the holder of an invitation link is shown.</summary>
/// <param name="ByThisPress">This very press accepted it, as against a link that was accepted before.</param>
public sealed record InvitationLanding(
    InvitationKind Kind, InvitationState State, string InviterName, string InviteeName, DateTimeOffset? ExpiresAt, bool ByThisPress = false)
{
    public static readonly InvitationLanding NotFound = new(InvitationKind.Studio, InvitationState.Unknown, string.Empty, string.Empty, null);

    public static readonly InvitationLanding TooMany = NotFound with { State = InvitationState.TooMany };
}
