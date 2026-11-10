// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
