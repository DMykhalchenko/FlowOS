// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>A visitor of an ad booked or asked to buy while the switch of this recipient was on.</summary>
public sealed record AllowAdClickCommand(AdsRecipient Recipient, Guid VisitorKey, string ClickId, string? UserAgent);
