// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Privacy;

// DEC-303 (D34-P2): the steps of an account-deletion request, in the order they can happen. Persisted by name inside the
// request's steps document, so a value is never renumbered; a new step is appended and the order lives in
// PrivacyRequest.RequiredStepsBeforeDeletion, not in the numbers.
public enum PrivacyRequestStepKind
{
    Confirmed = 0,
    Found = 1,
    SpacesNotified = 2,
    Executed = 3,
}
