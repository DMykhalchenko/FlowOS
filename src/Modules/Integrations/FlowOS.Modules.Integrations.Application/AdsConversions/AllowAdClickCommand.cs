// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>A visitor pressed «Дозволити».</summary>
public sealed record AllowAdClickCommand(AdsRecipient Recipient, Guid VisitorKey, string ClickId, string? UserAgent);
