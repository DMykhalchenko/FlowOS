// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Tenants;

// The typed refusal of a colour under AA: the message is the key a screen localises, the ratio is what it shows next to it («1,6 · замало»).
public sealed class TenantAccentContrastException(double ratio) : InvalidOperationException(TenantAccent.LowContrastError)
{
    public double Ratio { get; } = ratio;
}
