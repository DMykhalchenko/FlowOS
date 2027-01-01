// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>A visitor switched the recipient's advertising off.</summary>
public sealed record RefuseAdClickCommand(AdsRecipient Recipient, Guid VisitorKey);
