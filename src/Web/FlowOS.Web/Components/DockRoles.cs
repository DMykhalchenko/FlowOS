// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// The names a dock key can carry in DockKey.Role (D41-F6a, #7752). They are looked up by js/confirm-step.js through
// the data-dock-role attribute, which is what lets the focus find a key after the dock has been rebuilt.
public static class DockRoles
{
    // «Назад» of a confirmation step.
    public const string Back = "back";

    // The destructive key of a confirmation step.
    public const string Confirm = "confirm";

    // The key of the previous dock that OPENED the step. The page marks it; when the step is left by «Назад» or Esc the
    // focus goes back to it.
    public const string ConfirmOpener = "confirm-opener";
}
