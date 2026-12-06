// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Hiding;

public static class HidingRules
{
    // The reason lands in the audit entry. Ten characters is the floor the spec sets (practitioners/spec.md →
    // Catalogue hide); it is its own constant so a change to the account-control floor is not a change to this one.
    public const int MinReasonLength = 10;

    // DEC-317 / DEC-296 — the reason the TEACHER reads is a field of its own, never the operator's text above: what the audit needs and what a
    // person should be told are two different sentences. The bounds are the board's (PlatformTeachersHide).
    public const int MinDisplayReasonLength = 10;
    public const int MaxDisplayReasonLength = 200;
}
