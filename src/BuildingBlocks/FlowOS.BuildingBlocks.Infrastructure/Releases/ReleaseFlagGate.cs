// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using Microsoft.Extensions.Configuration;

namespace FlowOS.BuildingBlocks.Infrastructure.Releases;

/// <summary>
/// Reads release-flag state from <see cref="IConfiguration"/> at <see cref="ReleaseFlag.ConfigKey"/>
/// (e.g. <c>Release:Scheduling:RecurringSlots</c>). A missing key, or any value that does not parse as a
/// boolean <c>true</c> (<see cref="bool.TryParse(string, out bool)"/>, so <c>true</c>/<c>True</c> and
/// surrounding whitespace all count; anything else does not), resolves to <see langword="false"/> — so a
/// flag is dark until a stand's configuration explicitly turns it on (default-off). Reading the live
/// <see cref="IConfiguration"/> means a
/// configuration reload flips the flag without redeploying the binary; the gate itself is stateless and
/// registered as a singleton.
/// </summary>
public sealed class ReleaseFlagGate : IReleaseFlagGate
{
    private readonly IConfiguration _configuration;

    public ReleaseFlagGate(IConfiguration configuration) => _configuration = configuration;

    public bool IsEnabled(ReleaseFlag flag)
        => bool.TryParse(_configuration[flag.ConfigKey], out var enabled) && enabled;
}
