// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.PowerSchedule;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>What the premises of a class say on a catalogue row: the shelter and the generator their host marked (D52-C16b) and the planned power outage of their queue (DEC-409).</summary>
internal static class ClassCataloguePlaceFacts
{
    internal sealed record Place(bool Shelter, bool Generator, string? Queue);

    public static async Task<ClassCataloguePlacement> AddAsync(IServiceProvider sp, ClassCataloguePlacement placement, CancellationToken cancellationToken)
    {
        var repository = sp.GetRequiredService<IPlaceCharacteristicsRepository>();
        var places = new Dictionary<Guid, Place>();

        // Only a class held in its space's premises: an online class is held nowhere.
        foreach (var tenant in placement.Classes.Where(InPremises).Select(c => c.Slot.TenantId!.Value).Distinct())
        {
            var characteristics = await repository.FindAsync(new TenantId(tenant), cancellationToken).ConfigureAwait(false);
            if (characteristics is not null)
                places[tenant] = new Place(
                    Marked(characteristics.Amenities.Select(a => a.Key), PlaceAmenity.ShelterKey),
                    Marked(characteristics.Amenities.Select(a => a.Key), GetPlacePowerOutageHandler.GeneratorAmenityKey),
                    characteristics.PowerOutageQueue);
        }

        var reader = sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.IntegrationsPowerSchedule)
            ? sp.GetRequiredService<PowerOutageWindowReader>()
            : null;
        var cities = sp.GetRequiredService<ICityReference>();

        return placement with
        {
            Classes =
            [
                .. placement.Classes.Select(c => InPremises(c) && places.TryGetValue(c.Slot.TenantId!.Value, out var place)
                    ? c with { HasShelter = place.Shelter, HasGenerator = place.Generator, PowerWindows = Outage(reader, cities, c, place.Queue) }
                    : c),
            ],
        };
    }

    // Any missing piece (the flag, a queue, a region, today's data) is no line, never a guess.
    internal static string? Outage(PowerOutageWindowReader? reader, ICityReference cities, ClassCataloguePlaced c, string? queue)
    {
        if (reader is null
            || queue is null
            || c.Place is null
            || !cities.TryResolveLocality(c.Place.AddressLocality, out var city)
            || PowerScheduleRegions.RegionOfCity(city.Slug) is not { } region)
            return null;

        var windows = reader.WindowsDuring(region, queue, c.Slot.StartUtc, c.Slot.EndUtc);
        return windows.Count == 0 ? null : string.Join(", ", windows);
    }

    private static bool InPremises(ClassCataloguePlaced c) =>
        c.Slot.TenantId is not null && !string.Equals(c.Slot.Format, nameof(ClassFormat.Online), StringComparison.Ordinal);

    private static bool Marked(IEnumerable<string> keys, string key) => keys.Contains(key, StringComparer.OrdinalIgnoreCase);
}
