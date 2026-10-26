// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public enum TeacherSlugVerdict
{
    Free = 0,
    Taken = 1,
    Invalid = 2,
}

// #8497 — what the BecomeTeacher sheet shows under the address row. Invalid carries the domain's own
// message key (a shape error is not "taken", and the sheet says which rule broke); Taken carries a free
// address to offer instead.
public sealed record TeacherSlugCheck(TeacherSlugVerdict Verdict, string? ErrorKey, string? Suggestion);

// The person has no profile yet, or only a draft: their own profile never collides with itself, so the
// check is keyed by the actor, not a profile id. ADVISORY like IsSlugAvailableQuery — ActivateTeacherHandler
// runs the same uniqueness rule inside the write.
public sealed record CheckTeacherSlugQuery(PlatformActorId ActorId, string Slug, string City);

public sealed class CheckTeacherSlugHandler
{
    private const int SuggestionAttempts = 20;

    private readonly IPractitionerProfileRepository _profiles;

    public CheckTeacherSlugHandler(IPractitionerProfileRepository profiles) => _profiles = profiles;

    public async Task<TeacherSlugCheck> HandleAsync(CheckTeacherSlugQuery query, CancellationToken cancellationToken)
    {
        PractitionerSlug slug;
        try
        {
            slug = PractitionerSlug.From(query.Slug);
        }
        catch (InvalidOperationException ex)
        {
            return new TeacherSlugCheck(TeacherSlugVerdict.Invalid, ex.Message, null);
        }

        var own = await _profiles.FindByActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false);
        if (await IsFreeAsync(slug, own?.Id, cancellationToken).ConfigureAwait(false))
            return new TeacherSlugCheck(TeacherSlugVerdict.Free, null, null);

        var suggestion = await SuggestAsync(slug, query.City, own?.Id, cancellationToken).ConfigureAwait(false);
        return new TeacherSlugCheck(TeacherSlugVerdict.Taken, null, suggestion);
    }

    private async Task<bool> IsFreeAsync(PractitionerSlug slug, PractitionerProfileId? own, CancellationToken cancellationToken)
    {
        var holder = await _profiles.FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
        return holder is null || holder.Id == own;
    }

    // «olena-koval» taken → «olena-koval-kyiv» when a city is known, then «-2», «-3»… A candidate that
    // is not itself a valid address (too long, reserved) is skipped, never offered.
    private async Task<string?> SuggestAsync(PractitionerSlug taken, string city, PractitionerProfileId? own, CancellationToken cancellationToken)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(city))
            candidates.Add($"{taken.Value}-{PractitionerSlug.Derive(city).Value}");
        for (var n = 2; n < 2 + SuggestionAttempts; n++)
            candidates.Add($"{taken.Value}-{n}");

        foreach (var candidate in candidates)
        {
            if (!PractitionerSlug.TryFrom(candidate, out var parsed) || PractitionerSlug.IsReserved(parsed.Value))
                continue;
            if (await IsFreeAsync(parsed, own, cancellationToken).ConfigureAwait(false))
                return parsed.Value;
        }

        return null;
    }
}
