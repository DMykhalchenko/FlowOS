// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.PlatformServices;

/// <summary>The theme the person last resolved on this device: <c>light</c> or <c>dark</c>. Light before any echo exists.</summary>
public interface IThemePreference
{
    string Current { get; }
}
