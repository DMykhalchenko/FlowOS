// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;

namespace FlowOS.Tests.Component;

/// <summary>The release-flag gate as production ships it — every flag off — so a page test that does not care about a flag meets the dark default.</summary>
internal sealed class OffReleaseFlagGate : IReleaseFlagGate
{
    public bool IsEnabled(ReleaseFlag flag) => false;
}

/// <summary>A gate with exactly the named flags on, for the test of a flag's lit path.</summary>
internal sealed class OnlyReleaseFlagGate(params ReleaseFlag[] on) : IReleaseFlagGate
{
    public bool IsEnabled(ReleaseFlag flag) => on.Contains(flag);
}
