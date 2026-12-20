// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>A stretch of the picked day in which what the time is for (a hall) is taken (D47-P3, #10828 layer 3d-3): minutes from local midnight, <paramref name="ToMinutes"/> exclusive and at most 1440.
/// <paramref name="Reason"/> says what holds it — the studio's own class — and is null when it is somebody else's.</summary>
public sealed record TimeBusySpan(int FromMinutes, int ToMinutes, string? Reason = null);
