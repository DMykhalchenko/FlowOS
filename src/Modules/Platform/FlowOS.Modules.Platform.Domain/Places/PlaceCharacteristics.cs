// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Places;

public sealed class PlaceCharacteristics : ITenantOwned, IHasDomainEvents
{
    private readonly List<string> _disciplinesWelcomed = [];
    private readonly List<PlaceAmenity> _amenities = [];
    private readonly List<OwnAmenity> _ownAmenities = [];
    private readonly List<PlaceNearby> _nearby = [];
    private readonly List<object> _events = [];

    public TenantId TenantId { get; private set; }
    public IReadOnlyList<string> DisciplinesWelcomed => _disciplinesWelcomed.AsReadOnly();
    public IReadOnlyList<PlaceAmenity> Amenities => _amenities.AsReadOnly();
    public IReadOnlyList<OwnAmenity> OwnAmenities => _ownAmenities.AsReadOnly();
    public IReadOnlyList<PlaceNearby> Nearby => _nearby.AsReadOnly();

    /// <summary>
    /// The grid operator's outage queue of these premises, as the published schedule names it (a key such as <c>GPV3.1</c>), or null when the host
    /// has not said. A queue is what makes a schedule the premises' own: with none, no outage line is ever shown for a class here (DEC-409).
    /// </summary>
    public string? PowerOutageQueue { get; private set; }

    public const int MaxPowerOutageQueueLength = 32;
    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    private PlaceCharacteristics() { }

    public static PlaceCharacteristics Create(TenantId tenantId) => new() { TenantId = tenantId };

    public void SetDisciplinesWelcomed(IReadOnlyList<string> validatedNames, string actor, DateTimeOffset now)
    {
        _disciplinesWelcomed.Clear();
        _disciplinesWelcomed.AddRange(validatedNames);
        _events.Add(new DisciplinesWelcomedUpdated(TenantId, validatedNames, actor, now));
    }

    public const int MaxOwnAmenities = 10;

    // The whole set is replaced, like DisciplinesWelcomed: an owner edits the list in one sheet and
    // saves it. Empty means the host declared nothing — "no opinion", not "has nothing".
    public void SetAmenities(
        IReadOnlyList<PlaceAmenity> amenities, IReadOnlyList<OwnAmenity> ownAmenities, string actor, DateTimeOffset now)
    {
        if (amenities.Select(a => a.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != amenities.Count)
            throw new InvalidOperationException("place.amenity_duplicate");
        if (ownAmenities.Count > MaxOwnAmenities)
            throw new InvalidOperationException("place.own_amenities_limit");
        if (ownAmenities.Select(a => a.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() != ownAmenities.Count)
            throw new InvalidOperationException("place.own_amenity_duplicate");

        _amenities.Clear();
        _amenities.AddRange(amenities);
        _ownAmenities.Clear();
        _ownAmenities.AddRange(ownAmenities);
        _events.Add(new PlaceAmenitiesUpdated(TenantId, amenities.Select(a => a.Key).ToList(), ownAmenities.Count, actor, now));
    }

    // «Поруч»: a set apart from the amenities (DEC-229 item 2), replaced whole like them. One row per kind — a space has one nearest
    // metro and one parking answer, and two rows of a kind would be two answers. Empty means the host declared nothing.
    public void SetNearby(IReadOnlyList<PlaceNearby> nearby, string actor, DateTimeOffset now)
    {
        if (nearby.Select(n => n.Kind).Distinct().Count() != nearby.Count)
            throw new InvalidOperationException("place.nearby_duplicate");

        // Every row is checked again here: Rehydrate is the storage's door and builds without checking, so a row that came through it
        // must not reach a write unchecked.
        var checkedRows = nearby.Select(n => PlaceNearby.Build(n.Kind, n.Metres, n.Place)).ToList();

        _nearby.Clear();
        _nearby.AddRange(checkedRows);
        _events.Add(new PlaceNearbyUpdated(TenantId, nearby.Select(n => n.Kind).ToList(), actor, now));
    }

    // One value, replaced whole. Empty clears it — «no queue declared», which hides the outage line, never «this premises has no outages». The key is the
    // source's own and is not interpreted here: whether the region offers it is the surface's rule, because the list belongs to a source that changes.
    public void SetPowerOutageQueue(string? queue, string actor, DateTimeOffset now)
    {
        var value = string.IsNullOrWhiteSpace(queue) ? null : queue.Trim();
        if (value is not null && (value.Length > MaxPowerOutageQueueLength || value.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))))
            throw new InvalidOperationException("place.power_outage_queue_invalid");

        if (string.Equals(PowerOutageQueue, value, StringComparison.Ordinal))
            return;

        PowerOutageQueue = value;
        _events.Add(new PowerOutageQueueUpdated(TenantId, value, actor, now));
    }
}
