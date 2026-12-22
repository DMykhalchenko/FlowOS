// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// ADR-0032 §3. Persisted as a string, so a value may be added anywhere.
public enum FirstPartyTokenKind
{
    Access,
    Refresh,
}
