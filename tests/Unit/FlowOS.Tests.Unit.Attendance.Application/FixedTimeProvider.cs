// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Unit.Attendance.Application;

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public static FixedTimeProvider At20260115 { get; } = new(new DateTimeOffset(2026, 1, 15, 9, 0, 0, TimeSpan.Zero));

    public override DateTimeOffset GetUtcNow() => now;
}
