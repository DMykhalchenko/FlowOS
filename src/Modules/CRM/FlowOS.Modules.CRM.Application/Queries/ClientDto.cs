using FlowOS.Modules.CRM.Domain.Aggregates;

namespace FlowOS.Modules.CRM.Application.Queries;

public sealed record ClientDto(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    string? Phone,
    string Status,
    bool GdprConsentGiven,
    bool IsErased,
    string? PrivateNote = null,
    // #2278 — the client's platform identity, when linked (register-and-claim). Null = unregistered/
    // walk-in; the roster surface can list them but cannot resolve a TrustSubjectRef until DEC-057 ships.
    Guid? LinkedActorId = null)
{
    public static ClientDto From(Client c) =>
        new(c.Id.Value, c.FirstName, c.LastName, c.Email, c.Phone, c.Status.ToString(), c.GdprConsentGiven, c.IsErased, c.PrivateNote, c.LinkedActorId?.Value);
}
