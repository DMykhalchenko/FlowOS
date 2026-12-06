// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Pricing;

/// <summary>
/// D52-X66 / DEC-433 (#12216, layer 12): public copy that used to say online payment or the embedded booking button
/// need Pro. With <c>Release.Platform.ProLimits</c> on they are free up to a limit, so those lines read from a
/// <c>.Limits</c> twin of their key (boards LandingTrust, LandingFeatures, LandingSpace, LandingTeacher, DeskFirstRun,
/// DeskBecomeTeacher). With the flag off, or for a key with no twin, the key itself is read.
/// </summary>
public static class ProLimitsCopy
{
    public const string Suffix = ".Limits";

    public static string Text(IStringLocalizer localizer, IReleaseFlagGate gate, string key)
    {
        if (gate.IsEnabled(ReleaseFlags.PlatformProLimits))
        {
            var twin = localizer[key + Suffix];
            if (!twin.ResourceNotFound)
                return twin.Value;
        }

        return localizer[key].Value;
    }
}
