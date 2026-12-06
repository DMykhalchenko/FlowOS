// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Conversations.Domain.ValueObjects;

/// <summary>
/// Which basis the right to write rests on, as decided by the caller from the two kernel contracts (D24-A0-1,
/// D24-A0-2): a person with a person rests on the platform basis, a space with a person on the tenant basis.
/// <see cref="None"/> means no basis stands — the conversation may still be read, but nothing new is written.
/// </summary>
public enum WriteBasis
{
    None = 0,
    Platform = 1,
    Tenant = 2,

    // #9400 (DEC-397 item 1): a space with a teacher who works with it (an active collaboration, or they lead in it). Appended: the values above are fixed.
    Collaboration = 3,
    // DEC-425 (D52-X28): the pair has the platform on one side — «Підтримка FlowOS». Decided by the policy like the others; nobody is refused support. Appended: the values above are fixed.
    Support = 4,
    // D52-X63d (1, #12156): a teacher who answered a space's request for a teacher, and that space, while the request is open and 30 days after. Appended: the values above are fixed.
    RespondedToRequest = 5,
}
