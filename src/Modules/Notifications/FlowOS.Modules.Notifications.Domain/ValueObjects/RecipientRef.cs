// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

// WHO a notification is addressed to (#2671).
//
// This scheme was a string convention re-implemented at four call sites, and the divergence between them
// is the whole of this bug: `RequestNotificationHandler` accepted only `client:` on Telegram — so a
// teacher, who is nobody's client, could not be addressed at all — while the Email worker had already
// grown an `actor:` arm and the two parsers disagreed even on case sensitivity.
//
// The two kinds are not interchangeable, and neither is redundant:
//
//   · ACTOR — the person themselves (`PlatformActorId`; ADR-0016: "an actor is a HUMAN — teacher,
//     student, host"). Reaches a person in any role, including one who is nobody's customer.
//   · CLIENT — the identity a STUDIO holds for a person (a CRM row). Scoped to one tenant, and the only
//     thing that exists for a walk-in the studio typed in by hand, who has no account to be an actor of.
//
// An actor ref is the general case and a client ref the studio-local one — so a channel that can resolve
// an actor can reach everybody, and one that can only resolve a client can reach only customers. That is
// precisely why "reachable" must never again be *defined* as "is a client".
public readonly record struct RecipientRef
{
    public const string ActorKind = "actor";
    public const string ClientKind = "client";

    private RecipientRef(string kind, Guid id)
    {
        Kind = kind;
        Id = id;
    }

    public string Kind { get; }
    public Guid Id { get; }

    public bool IsActor => Kind == ActorKind;
    public bool IsClient => Kind == ClientKind;

    public static RecipientRef ForActor(Guid actorId) => new(ActorKind, actorId);

    public static RecipientRef ForClient(Guid clientId) => new(ClientKind, clientId);

    // Case-insensitive on purpose: the two hand-rolled parsers this replaces disagreed — the dispatcher
    // lower-cased, the request guard did not — so a ref could pass validation and then fail to route.
    public static bool TryParse(string? value, out RecipientRef recipient)
    {
        recipient = default;

        if (string.IsNullOrWhiteSpace(value))
            return false;

        var parts = value.Split(':', 2);
        if (parts.Length != 2 || !Guid.TryParse(parts[1], out var id))
            return false;

        if (ActorKind.Equals(parts[0], StringComparison.OrdinalIgnoreCase))
        {
            recipient = ForActor(id);
            return true;
        }

        if (ClientKind.Equals(parts[0], StringComparison.OrdinalIgnoreCase))
        {
            recipient = ForClient(id);
            return true;
        }

        return false;
    }

    public override string ToString() => $"{Kind}:{Id}";
}
