// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Profile;

/// <summary>The items of a student's profile checklist (D52-P11, board <c>ProfileChecklistStudent</c>), in the order the sheet lists them.</summary>
public enum StudentProfileItem
{
    Photo = 0,
    FullName = 1,
    Phone = 2,
    Email = 3,
    Interests = 4,

    // D52-P11b (owner 03.12): optional — drawn last, never counted in «N з 5» and never keeps a reminder alive.
    Favourites = 5,
}

/// <param name="Item">Which item.</param>
/// <param name="Done">The fact is on the person's profile.</param>
/// <param name="Optional">Outside the count (<see cref="StudentProfileItem.Favourites"/>).</param>
public sealed record StudentProfileItemState(StudentProfileItem Item, bool Done, bool Optional = false);

/// <summary>The facts the checklist is computed from, read by <see cref="IStudentProfileChecklistClient"/>.</summary>
public sealed record StudentProfileFacts(bool HasPhoto, string? DisplayName, string? Phone, string? Email, int Interests, bool FollowsAnyone);

/// <summary>
/// «Профіль учня · N з 5 готово» (D52-P11, D52-P11b): the five required items — a photo, a name AND a surname, a phone, an e-mail, «Що цікавить» — and the
/// optional sixth, a teacher or space in favourites. <see cref="DoneCount"/> and <see cref="Total"/> count the required ones only, so a profile is complete
/// without favourites.
/// </summary>
public sealed record StudentProfileChecklist(IReadOnlyList<StudentProfileItemState> Items)
{
    public int Total => Items.Count(i => !i.Optional);

    public int DoneCount => Items.Count(i => !i.Optional && i.Done);

    public bool IsComplete => DoneCount == Total;

    public StudentProfileItemState this[StudentProfileItem item] => Items.Single(i => i.Item == item);

    public static StudentProfileChecklist For(StudentProfileFacts facts) =>
        new([
            new(StudentProfileItem.Photo, facts.HasPhoto),
            new(StudentProfileItem.FullName, HasNameAndSurname(facts.DisplayName)),
            new(StudentProfileItem.Phone, !string.IsNullOrWhiteSpace(facts.Phone)),
            new(StudentProfileItem.Email, !string.IsNullOrWhiteSpace(facts.Email)),
            new(StudentProfileItem.Interests, facts.Interests > 0),
            new(StudentProfileItem.Favourites, facts.FollowsAnyone, Optional: true),
        ]);

    // A person has one display name (no first/last split): «Ім'я та прізвище» is done when it holds at least two words.
    private static bool HasNameAndSurname(string? displayName) =>
        displayName is not null && displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length >= 2;

    /// <summary>Where each item is fixed: its own settings category, and for favourites the catalogue, where «В обране» is pressed on a teacher's or space's page.</summary>
    public static string FixHref(StudentProfileItem item) => item switch
    {
        StudentProfileItem.Photo or StudentProfileItem.FullName => "/settings?active=" + FlowOS.Web.Settings.SettingsCategoryIds.Profile,
        StudentProfileItem.Phone or StudentProfileItem.Email => "/settings?active=" + FlowOS.Web.Settings.SettingsCategoryIds.Security,
        StudentProfileItem.Interests => "/settings?active=" + FlowOS.Web.Settings.SettingsCategoryIds.Disciplines,
        StudentProfileItem.Favourites => "/practitioners",
        _ => throw new ArgumentOutOfRangeException(nameof(item), item, null),
    };
}
