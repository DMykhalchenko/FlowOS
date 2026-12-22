// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// Why a device session ended (ADR-0032 §5). Persisted as a string, so a value may be added anywhere.
public enum DeviceSessionRevokeReason
{
    SignedOut,
    EndedByPerson,
    SecurityStampChanged,
    RefreshReused,
}
