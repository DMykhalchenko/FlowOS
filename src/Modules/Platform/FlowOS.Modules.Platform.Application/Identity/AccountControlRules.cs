// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

public static class AccountControlRules
{
    // The reason is what the audit entry and, for a Violation lock, the person read. Ten characters is
    // the floor the spec sets for every operator action that asks for one (users/spec.md → Account controls).
    public const int MinReasonLength = 10;
}
