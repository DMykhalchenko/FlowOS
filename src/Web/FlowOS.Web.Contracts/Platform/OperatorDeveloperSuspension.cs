// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Platform;

/// <summary><paramref name="Kind"/> is null for a developer who suspended themselves: the operator cannot lift that one.</summary>
public sealed record OperatorDeveloperSuspension(OperatorSuspensionKind? Kind, string? Reason, DateTimeOffset At);
