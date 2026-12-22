// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// The answer to «may this token be used now» (ADR-0032 §3, §5). Every value but Valid is a 401 for the caller.
public enum FirstPartyTokenCheck
{
    Valid,
    Expired,
    Revoked,
    StampChanged,
    Reused,
}
