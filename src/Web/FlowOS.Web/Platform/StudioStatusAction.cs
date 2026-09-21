// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Platform;

/// <summary>The three lifecycle changes an operator can make to a studio (#5979).</summary>
public enum StudioStatusAction
{
    Suspend = 0,
    Activate = 1,
    Deactivate = 2,
}
