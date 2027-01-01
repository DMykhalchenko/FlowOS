// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Public;

/// <summary>The public page of a teacher in one read (#13988). The web answers it inside the server, the app over the first-party API.</summary>
public interface ITeacherPageReader
{
    /// <summary>The page behind <c>/p/{slug}</c>, or null when there is no public profile at that address.</summary>
    /// <param name="viewer">Who looks: only <see cref="TeacherPage.Favorite"/> depends on it.</param>
    Task<TeacherPage?> ReadAsync(string slug, PlatformActorId? viewer, CancellationToken cancellationToken);
}

/// <summary>A space where the teacher works, as the page names it.</summary>
public sealed record TeacherPageStudio(string? Name, string? Slug, string? LogoRef);

/// <summary>Everything the page draws, and nothing it does not: the app gets the same as anybody who opens the address.</summary>
/// <param name="AvatarRef">The media key of the person's photo.</param>
/// <param name="Audiences">The names of «Для кого» in the language that was asked for.</param>
/// <param name="Instagram">The account the teacher confirmed through Instagram; it replaces a typed one.</param>
/// <param name="Conducted">The classes the teacher has held.</param>
/// <param name="Gifts">The plans the teacher sells as a gift; none while it is switched off.</param>
/// <param name="SeekOn">Whether the teacher can be asked for a class («Немає зручного часу?»).</param>
/// <param name="Favorite">Whether the viewer has the teacher «В обраному»; null for nobody in particular and for the teacher themselves.</param>
public sealed record TeacherPage(
    PublicPractitionerProfileDto Profile,
    string? AvatarRef,
    IReadOnlyList<PublicPractitionerSessionDto> Sessions,
    IReadOnlyList<TeacherPageStudio> Studios,
    IReadOnlyList<PublicContentPageLink> Pages,
    IReadOnlyList<string> Audiences,
    string? Instagram,
    int Conducted,
    bool HasPlans,
    IReadOnlyList<TeacherMembershipPlanDto> Gifts,
    bool SeekOn,
    ClassCatalogueLink? MoreClasses,
    ClassCataloguePeers? Peers,
    bool? Favorite)
{
    public bool HasGifts => Gifts.Count > 0;

    private const string InstagramNetwork = "Instagram";

    // Meta v2 L1 (#10243, meta-integration-v2.md §4): the Instagram of «Зв'язок» comes from the teacher's confirmed connection, not from the typed
    // link — it replaces a typed Instagram (or stands first when none was typed); the other networks are as typed.
    public IReadOnlyList<SocialLinkDto> ContactLinks()
    {
        var typed = Profile.SocialLinks ?? [];
        return Instagram is null
            ? typed
            : [new SocialLinkDto(InstagramNetwork, $"https://www.instagram.com/{Instagram}/"), .. typed.Where(l => !l.Network.Equals(InstagramNetwork, StringComparison.OrdinalIgnoreCase))];
    }

    public bool IsConfirmed(SocialLinkDto link) => Instagram is not null && link.Network.Equals(InstagramNetwork, StringComparison.OrdinalIgnoreCase);
}
