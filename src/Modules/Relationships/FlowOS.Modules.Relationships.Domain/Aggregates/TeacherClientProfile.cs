// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// DEC-097 (owner ruling, Q1/Q4) — the teacher-facing, per-client mutable state that a TeacherClientAct
// row must NOT carry: a one-time name snapshot, and a per-client visibility preference. Deliberately
// NOT StudentProfile (owner ruling Q1): a studio-derived client never opted into the platform-wide,
// no-studio ClientBase/discovery surface StudentProfile backs, so the two name spaces stay unshared.
// One row per (TeacherId, ClientActorId) pair.
public sealed class TeacherClientProfile : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public TeacherClientProfileId Id { get; private set; }
    public PlatformActorId ActorId => TeacherId;
    public PlatformActorId TeacherId { get; private set; }
    public PlatformActorId ClientActorId { get; private set; }
    // First-name-only snapshot (DEC-097), captured once at first contact, never re-synced from CRM.
    // Cleared, never repopulated, on ClientDataErased (INV-REL-004).
    public string? DisplayLabel { get; private set; }
    public bool Hidden { get; private set; }
    // DEC-393 — the teacher's own private note about this person: read and written by the teacher alone, never by the person, a studio or an administrator. Cleared on erasure (INV-REL-004).
    public string? Note { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private TeacherClientProfile() { }

    private TeacherClientProfile(
        TeacherClientProfileId id, PlatformActorId teacherId, PlatformActorId clientActorId, string? displayLabel)
    {
        Id = id;
        TeacherId = teacherId;
        ClientActorId = clientActorId;
        DisplayLabel = displayLabel;
    }

    public static TeacherClientProfile ProvisionOnFirstContact(
        PlatformActorId teacherId, PlatformActorId clientActorId, string? displayLabel, DateTimeOffset now)
    {
        if (teacherId == clientActorId)
            throw new InvalidOperationException("relationships.self_act_forbidden");

        var profile = new TeacherClientProfile(TeacherClientProfileId.New(), teacherId, clientActorId, displayLabel)
        {
            CreatedAtUtc = now
        };
        return profile;
    }

    // Erasure scrubs the label; the profile row (and the act count it stands for) persists — mirrors
    // how Order ledgers survive Client.Erase (DEC-097).
    public void ScrubOnClientDataErased()
    {
        DisplayLabel = null;
        Note = null;
    }

    public const int NoteMaxLength = 2000;

    // An empty note is no note; trailing blanks are not content.
    public void SetNote(string? note)
    {
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmed is { Length: > NoteMaxLength })
            throw new InvalidOperationException("relationships.note_too_long");

        Note = trimmed;
    }

    // Owner ruling Q4 — per-client only, teacher's own view, never touches a TeacherClientAct row.
    public void SetHidden(bool hidden, DateTimeOffset now)
    {
        if (Hidden == hidden)
            return;

        Hidden = hidden;
        _domainEvents.Add(new TeacherClientVisibilityChanged(Id, TeacherId, ClientActorId, hidden, now));
    }
}
