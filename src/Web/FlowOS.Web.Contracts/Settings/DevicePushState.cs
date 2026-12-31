// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

/// <summary>What the phone says about notices of this app.</summary>
public enum DevicePushState
{
    /// <summary>The build or the phone has no push: no row is drawn.</summary>
    Unsupported = 0,

    /// <summary>The phone will ask the person when the app asks for it.</summary>
    CanAsk = 1,
    On = 2,

    /// <summary>Only the settings of the phone change it.</summary>
    Denied = 3,
}
