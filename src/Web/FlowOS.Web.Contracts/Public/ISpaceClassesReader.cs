// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;

namespace FlowOS.Web.Public;

/// <summary>The full public schedule of a space (#14047), for a screen with no server behind it: the app over the first-party API.</summary>
public interface ISpaceClassesReader
{
    /// <summary>The longest window one read answers: two of the month's six-week grids and a few days to spare.</summary>
    public const int MaxDays = 100;

    /// <summary>The classes of a space from <paramref name="from"/> to <paramref name="to"/> that have not started, or null when nobody is owed a page at that address.</summary>
    Task<SpaceClasses?> ReadAsync(string slug, DateTimeOffset from, DateTimeOffset to, bool withHead, PlatformActorId viewer, CancellationToken cancellationToken);
}

/// <param name="Trial">The first-class offer of the space; a class may have one of its own.</param>
/// <param name="Head">What the page says about the space itself; read once, with the first window.</param>
public sealed record SpaceClasses(string Name, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial, SpaceClassesHead? Head = null)
{
    /// <summary>The picture of the soonest class that has one (#3884): the page lists many classes, so no single one is «the» picture.</summary>
    [JsonIgnore] public string? NearestImage => Slots.OrderBy(s => s.StartUtc).FirstOrDefault(s => s.ImageUrl is not null)?.ImageUrl;
}

/// <param name="Photo">The first photo of the space's gallery, for the wide screen.</param>
/// <param name="SubscribeHref">The space's own public calendar feed; null while the space has not turned it on.</param>
/// <param name="SeekOn">Whether the space can be asked for a class («Немає зручного часу?»).</param>
public sealed record SpaceClassesHead(
    string? StreetAddress = null,
    string? AddressLocality = null,
    District? District = null,
    string? LogoRef = null,
    string? Photo = null,
    string? GoogleBusinessProfileUrl = null,
    bool IsBookingOpen = true,
    DateTimeOffset? BookingOpensAtUtc = null,
    string? SubscribeHref = null,
    bool SeekOn = false,
    ClassCatalogueLink? MoreClasses = null,
    ClassCatalogueLink? Guide = null);
