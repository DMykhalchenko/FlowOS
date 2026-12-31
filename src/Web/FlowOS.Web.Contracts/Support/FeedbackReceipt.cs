// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Support;

/// <summary>What the sent screen tells the sender: the number of the report to quote and the error number added for them.</summary>
public sealed record FeedbackReceipt(int Number, string? TraceId);
