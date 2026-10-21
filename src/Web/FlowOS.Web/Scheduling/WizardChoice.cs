// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// #7431 — one line of a wizard choice sheet («Хто організовує», «Хто веде»): the board draws a leading mark, the name, the role on the right and a tick on the chosen one.
public enum WizardAvatar
{
    // A person with an account: a filled circle (a photo when there is one, else the initials).
    Person,

    // A space: a rounded square.
    Space,

    // A leader with no account (an «інструктор», DEC-031): a dashed circle.
    Dashed,
}

public sealed record WizardChoice(string Id, string Name, string Role, WizardAvatar Avatar, string? ImageUrl = null);
