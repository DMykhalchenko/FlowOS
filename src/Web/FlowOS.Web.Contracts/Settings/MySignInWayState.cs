// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

public enum MySignInWayState
{
    NotLinked = 0,
    Linked = 1,

    /// <summary>Not linked, and this server cannot link it.</summary>
    Unavailable = 2,
}
