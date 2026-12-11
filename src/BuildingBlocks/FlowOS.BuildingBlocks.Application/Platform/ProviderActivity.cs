// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// What a module RECORDED about one outside service, for the operator's table of providers (DEC-321, D37-I1): the moment of
/// its newest recorded event and how many of its recorded events failed inside the window. Counts and a date only — no
/// subject, no payload, no key. A module that records nothing about a service gives no activity at all (null), which the
/// page says as «невідомо», never as zero.
/// </summary>
/// <param name="LastEventAtUtc">The newest recorded event of the service, success or failure; null when none was ever recorded.</param>
/// <param name="FailuresInWindow">Recorded failures inside the window asked for.</param>
public sealed record ProviderActivity(DateTimeOffset? LastEventAtUtc, int FailuresInWindow);
