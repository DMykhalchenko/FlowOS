// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Tenants;

// The typed refusal of a colour under AA: the message is the key a screen localises, the ratio is what it shows next to it («1,6 · замало»).
public sealed class TenantAccentContrastException : InvalidOperationException
{
    public TenantAccentContrastException()
        : base(TenantAccent.LowContrastError)
    {
    }

    public TenantAccentContrastException(string message)
        : base(message)
    {
    }

    public TenantAccentContrastException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public TenantAccentContrastException(double ratio)
        : base(TenantAccent.LowContrastError)
    {
        Ratio = ratio;
    }

    public double Ratio { get; }
}
