// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>A visitor pressed «Не дозволяти».</summary>
public sealed record RefuseAdClickCommand(AdsRecipient Recipient, Guid VisitorKey);
