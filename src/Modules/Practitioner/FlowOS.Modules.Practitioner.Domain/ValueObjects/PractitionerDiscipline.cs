// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

// A discipline the teacher teaches. Name is the stored key and is never renamed (D49 §2a-1). IsMain (★, at most
// three on a profile), SinceYear («з 2012») and Credential («сертифікат або освіта») are the teacher's own words
// about it (D49-D11); SinceYear is independent of the profile-wide PracticeSince. The lower bound of the year is
// checked here; «not in the future» needs a clock and lives on the aggregate.
public readonly record struct PractitionerDiscipline
{
    public const int MaxCredentialLength = 300;
    public const int MaxMain = 3;
    public const int MaxOwn = 5;
    public const int MaxOwnNameLength = 30;
    public const int MinTakedownReasonLength = 10;

    public string Name { get; }
    public string Category { get; }
    public DisciplineElement Element { get; }
    public bool IsMain { get; }
    public int? SinceYear { get; }
    public string? Credential { get; }

    // The teacher's own («своя») discipline (D49-D7): not in the system catalogue, so Category holds its direction key and
    // Element is a neutral default. It is shown on /p only and never offered in a filter.
    public bool IsOwn { get; }

    public PractitionerDiscipline(
        string name, string category, DisciplineElement element,
        bool isMain = false, int? sinceYear = null, string? credential = null, bool isOwn = false)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("practitioner.discipline_name_required");

        if (string.IsNullOrWhiteSpace(category))
            throw new InvalidOperationException("practitioner.discipline_category_required");

        if (sinceYear is < PracticeSince.EarliestYear)
            throw new InvalidOperationException("practitioner.discipline_since_year_too_early");

        var text = string.IsNullOrWhiteSpace(credential) ? null : credential.Trim();
        if (text is { Length: > MaxCredentialLength })
            throw new InvalidOperationException("practitioner.discipline_credential_too_long");

        Name = name;
        Category = category;
        Element = element;
        IsMain = isMain;
        SinceYear = sinceYear;
        Credential = text;
        IsOwn = isOwn;
    }

    public bool HasDetail => IsMain || SinceYear is not null || Credential is not null;

    // The credential is free personal text: it is shown on /p and never travels in an event (like the meeting link).
    public PractitionerDiscipline WithoutCredential() => new(Name, Category, Element, IsMain, SinceYear, isOwn: IsOwn);

    public PractitionerDiscipline WithDetail(bool isMain, int? sinceYear, string? credential) =>
        new(Name, Category, Element, isMain, sinceYear, credential, IsOwn);
}
