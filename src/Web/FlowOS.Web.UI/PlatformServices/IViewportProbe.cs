// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.PlatformServices;

/// <summary>«Phone or desk» is a fact of the screen, asked once at the gesture that needs it. Where it cannot be asked the answer is «phone».</summary>
public interface IViewportProbe
{
    /// <summary>The width from which a sheet is the right-hand panel.</summary>
    public const int PanelMinWidth = 1024;

    Task<bool> IsDeskAsync();
}
