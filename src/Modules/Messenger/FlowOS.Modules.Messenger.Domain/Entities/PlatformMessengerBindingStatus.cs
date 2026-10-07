// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Domain.Entities;

// Persisted as a STRING (DEC-167), so unlike MessengerBindingStatus there is no ordinal to renumber and
// a value may be added anywhere. Not the same enum on purpose: the studio binding's Pending = 3 means "a
// PSID is known, the person is not"; this Pending means "the person is known, the PSID is not".
public enum PlatformMessengerBindingStatus
{
    Pending,
    Active,
    Revoked,
    Failed,
}
