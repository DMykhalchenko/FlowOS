// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

// What became of the message to the person. Three answers, not a bool: «no channel» is a fact about the
// account the operator was told BEFORE confirming, «failed» is a delivery that did not happen and the
// operator must hear about, and collapsing them would make the sheet's promise unverifiable.
public enum AccountNotificationOutcome
{
    Sent = 0,
    NoChannel = 1,
    Failed = 2,
    NotApplicable = 3
}
