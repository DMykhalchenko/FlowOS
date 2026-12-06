// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Hiding;

// The dot-namespaced codes of the hiding layer, in one place: the domain and the handler throw them and the page
// matches them, and a renamed literal on one side would silently turn the other into the generic failure.
public static class HidingErrors
{
    public const string CatalogueAlreadyHidden = "hiding.catalogue_already_hidden";
    public const string CatalogueNotHidden = "hiding.catalogue_not_hidden";
    public const string AccountAlreadyLocked = "hiding.account_already_locked";
    public const string AccountNotLocked = "hiding.account_not_locked";
    public const string ReasonRequired = "hiding.reason_required";
    public const string DisplayReasonRequired = "hiding.display_reason_required";

    // Someone changed the same person between this request's read and its write (a lost version race, or a
    // first row inserted by another request). Nothing was applied; the operator reloads and looks again.
    public const string ConcurrentChange = "hiding.concurrent_change";
}
