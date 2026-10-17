// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

public sealed class Hall : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public HallId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int Capacity { get; private set; }
    public string? Equipment { get; private set; }
    public string? PhotoUrl { get; private set; }

    // When the hall was created; set once and never changed, so a rename cannot move a hall in any order built on it (#7876). Halls that
    // existed before it did carry the time of their HallCreated fact where one was found, else a fixed early instant shared by all of them.
    public DateTimeOffset CreatedAtUtc { get; private set; }

    // #2530 (page-canon §6c B, RES-005) — the practices this space welcomes. It is the SPACE's condition,
    // distinct from the practitioner's discipline (what they teach) and the student's preference (what
    // they seek). Empty = the host has declared nothing, which means "no opinion", NOT "welcomes nothing":
    // every existing space starts empty, and reading empty as a prohibition would make them all
    // unschedulable overnight.
    //
    // It never BLOCKS a booking. place-characteristics-schema.md: "matching is a read-model concern…
    // not a hard constraint" — "the system surfaces matches and mismatches; humans decide". A class
    // scheduled into a space that does not welcome its practice produces a mismatch HINT, never a refusal.
    // That is deliberately the opposite of the student's own hard filter (§6c A): your own choice filters
    // FOR you; a host's declaration only INFORMS another human.
    public IReadOnlyList<string> DisciplinesWelcomed { get; private set; } = [];

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    private Hall() { }

    private Hall(HallId id, TenantId tenantId, string name, int capacity, string? equipment, string? photoUrl,
        IReadOnlyList<string> disciplinesWelcomed, DateTimeOffset createdAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        Capacity = capacity;
        Equipment = equipment;
        PhotoUrl = photoUrl;
        DisciplinesWelcomed = disciplinesWelcomed;
        CreatedAtUtc = createdAtUtc;
    }

    public static Hall Create(TenantId tenantId, string name, int capacity, string? equipment = null,
        string? photoUrl = null, IReadOnlyList<string>? disciplinesWelcomed = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("schedule.hall_name_required");
        if (name.Length > 120)
            throw new InvalidOperationException("schedule.hall_name_too_long");
        if (capacity <= 0)
            throw new InvalidOperationException("schedule.hall_capacity_invalid");

        var now = DateTimeOffset.UtcNow;
        var hall = new Hall(HallId.New(), tenantId, name.Trim(), capacity, equipment?.Trim(), photoUrl?.Trim(),
            Normalize(disciplinesWelcomed), now);
        hall._domainEvents.Add(new HallCreated(tenantId, hall.Id, hall.Name, hall.Capacity, now));
        return hall;
    }

    public void Update(string name, int capacity, string? equipment, string? photoUrl,
        IReadOnlyList<string>? disciplinesWelcomed = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("schedule.hall_name_required");
        if (name.Length > 120)
            throw new InvalidOperationException("schedule.hall_name_too_long");
        if (capacity <= 0)
            throw new InvalidOperationException("schedule.hall_capacity_invalid");

        Name = name.Trim();
        Capacity = capacity;
        Equipment = equipment?.Trim();
        PhotoUrl = photoUrl?.Trim();
        DisciplinesWelcomed = Normalize(disciplinesWelcomed);
        _domainEvents.Add(new HallUpdated(TenantId, Id, Name, Capacity, DateTimeOffset.UtcNow));
    }

    // Does this space welcome that practice? "Declared nothing" is not a refusal — see DisciplinesWelcomed.
    public bool Welcomes(string discipline) =>
        DisciplinesWelcomed.Count == 0
        || DisciplinesWelcomed.Any(d => string.Equals(d, discipline, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<string> Normalize(IReadOnlyList<string>? disciplines) =>
        disciplines is null
            ? []
            : [.. disciplines
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Select(d => d.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)];
}
