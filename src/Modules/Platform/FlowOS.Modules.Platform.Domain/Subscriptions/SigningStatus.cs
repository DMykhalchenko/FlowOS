// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

public enum SigningStatus
{
    Pending,
    AwaitingSignature,
    Signed,
    VerificationFailed,
    Expired,
    Cancelled,
}
