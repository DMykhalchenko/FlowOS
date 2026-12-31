// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

/// <summary>The chat that connects a channel once the person writes there, or why there is none.</summary>
public sealed record NoticeChannelLink(string? Address, string? Refusal = null);
