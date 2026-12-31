// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

/// <summary>One way notices reach a person outside FlowOS. A channel that is neither connected nor connectable is not listed.</summary>
/// <param name="SpaceId">The space whose bot this Telegram is; null for a channel of the person's own.</param>
/// <param name="Detail">The space or the account it belongs to.</param>
/// <param name="Awaiting">Asked for and not confirmed yet: the person has not written to it.</param>
public sealed record NoticeChannel(NoticeChannelKind Kind, Guid? SpaceId, string? Detail, bool Connected, bool Awaiting = false);
