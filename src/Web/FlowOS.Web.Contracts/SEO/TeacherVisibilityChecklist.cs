// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Web.SEO;

/// <summary>
/// The completeness checklist of a TEACHER's public page (D52-V2a, #9982, board <c>VisibilityChecklistTeach</c>, «N з 6»): only what a teacher fixes themselves — the main photo (the first of the gallery, or the photo of the account, which the page shows when the gallery is empty: owner 29.12, #13713), «Про мене», the
/// directions, a contact in «Зв'язок» (a phone or a messenger), classes in the next 14 days (in any space or online), the page address. There are NO map items, with a hall or without: the address of a hall is the hall's own business.
/// Every item is read from the facts the public page and its markup read, so «done» means «a crawler reads it there».
/// </summary>
public sealed record TeacherVisibilityChecklist(IReadOnlyList<VisibilityItemState> Items) : IVisibilityChecklist
{
    public int Total => Items.Count;

    public int DoneCount => Items.Count(i => i.Done);

    public bool IsComplete => DoneCount == Total;

    public VisibilityItemState this[VisibilityItem item] => Items.Single(i => i.Item == item);

    /// <summary>The networks that count as «a phone or a messenger»: a person can write to the teacher there.</summary>
    private static readonly string[] ContactNetworks = ["Telegram", "Viber"];

    /// <param name="upcomingClassesInWindow">The teacher's public classes starting inside the next 14 days, wherever they are held.</param>
    /// <param name="hasAvatar">The account carries a photo of the person.</param>
    public static TeacherVisibilityChecklist For(PractitionerProfileDto profile, int upcomingClassesInWindow, bool hasAvatar) =>
        new([
            new(VisibilityItem.Photo, hasAvatar || profile.GalleryRefs.Count > 0),
            new(VisibilityItem.AboutMe, !string.IsNullOrWhiteSpace(profile.Bio)),
            new(VisibilityItem.Disciplines, profile.Disciplines.Count > 0),
            new(VisibilityItem.Contact, (profile.SocialLinks ?? []).Any(l => ContactNetworks.Contains(l.Network, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(l.Url))),
            new(VisibilityItem.ClassesInTwoWeeks, upcomingClassesInWindow > 0, Count: upcomingClassesInWindow),
            PageAddress(profile.Slug),
        ]);

    private static VisibilityItemState PageAddress(string slug)
    {
        var isPhone = PractitionerSlug.LooksLikePhone(slug);
        return new(VisibilityItem.PageAddress, !isPhone, PageAddressIsPhone: isPhone);
    }
}
