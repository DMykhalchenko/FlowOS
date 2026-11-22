// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Domain.Aggregates;

namespace FlowOS.Modules.CRM.Application.Queries;

public sealed record ClientDto(
    Guid Id,
    string FirstName,
    string LastName,
    string? Email,
    string? Phone,
    string Status,
    bool GdprConsentGiven,
    bool IsErased,
    string? PrivateNote = null,
    // #2278 — the client's platform identity, when linked (register-and-claim). Null = unregistered/
    // walk-in; the roster surface can list them but cannot resolve a TrustSubjectRef until DEC-057 ships.
    Guid? LinkedActorId = null,
    // #2542 — when this relationship began. The roster had no axis to sort or window on, which is why it
    // could not become a feed cell (#2540) and why «new student» had to be inferred from other modules'
    // events instead of read off the person.
    DateTimeOffset RelationshipStartedAt = default,
    // DEC-277 D27-S1 — how the person came onto the list; null when it was not recorded (a row from before the field).
    string? Origin = null,
    // DEC-282 item 5 (D28-K9) — the phone was typed without a code and nothing proved it; the host's card says so.
    bool IsPhoneUnconfirmed = false,
    // D52-V1 — the phone was copied from the person's account (and follows it); a number the space typed itself is its own data whatever the student shares.
    bool PhoneFromAccount = false)
{
    public static ClientDto From(Client c) =>
        new(c.Id.Value, c.FirstName, c.LastName, c.Email, c.Phone, c.Status.ToString(), c.GdprConsentGiven, c.IsErased, c.PrivateNote, c.LinkedActorId?.Value, c.RelationshipStartedAt, c.Origin?.ToString(), c.IsPhoneUnconfirmed, c.PhoneFromAccount);
}
