// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Notifications;

// DEC-366 / D42-W3, D42-K-E2 — a class with no studio speaks in the name of its TEACHER: the From display name reads «{teacher} через FlowOS»,
// the address stays the platform's no-reply. The owner's rule for the name (2026-10-17 23:20): the display name, then the first and last name from the
// profile, then «Ваш викладач» — never empty, never an e-mail address in place of a name.
//
// The model has no separate first and last name: the person's names are the DisplayName of the PractitionerProfile (every teacher of a studio-less
// class has one — the slot's owner is a practitioner) and of the StudentProfile. So the second step is read from the StudentProfile, and the question
// whether that is the owner's «first and last name» is open (said in the PR).
public static class StudioLessSender
{
    private const string FallbackUk = "Ваш викладач";
    private const string FallbackEn = "Your teacher";

    /// <summary>The first candidate that is a usable name — not blank, not an e-mail address — cleaned of control characters; null when none is.</summary>
    public static string? Choose(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            var cleaned = EmailSenderName.Clean(candidate);
            if (cleaned is null || cleaned.Contains('@', StringComparison.Ordinal))
                continue;

            return cleaned;
        }

        return null;
    }

    /// <summary>The request parameters that make a notification speak in the teacher's name; the name is left out when none was found.</summary>
    public static Dictionary<string, string> Parameters(string? teacherName, Dictionary<string, string>? into = null)
    {
        var parameters = into ?? [];
        parameters[NotificationParameterKeys.SenderIsTeacher] = "1";
        if (Choose(teacherName) is { } name)
            parameters[NotificationParameterKeys.SenderName] = name;

        return parameters;
    }

    /// <summary>The From display name for a request that carries <see cref="NotificationParameterKeys.SenderIsTeacher"/>, in the render culture; null for any other request.</summary>
    public static string? FromNameOf(IReadOnlyDictionary<string, string> parameters)
    {
        if (!parameters.TryGetValue(NotificationParameterKeys.SenderIsTeacher, out var marker) || marker != "1")
            return null;

        using var _ = NotificationCulture.Render();
        var ukrainian = IsUkrainian();
        var name = parameters.TryGetValue(NotificationParameterKeys.SenderName, out var stored) ? Choose(stored) : null;
        name ??= ukrainian ? FallbackUk : FallbackEn;

        return Through(name, ukrainian);
    }

    /// <summary>«{name} через FlowOS» in the render culture — the one shape of a From name that speaks for someone else (D42-K-E2); <paramref name="name"/> is already clean.</summary>
    internal static string Through(string name)
    {
        using var _ = NotificationCulture.Render();
        return Through(name, IsUkrainian());
    }

    private static bool IsUkrainian() => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk";

    private static string Through(string name, bool ukrainian) => ukrainian ? $"{name} через FlowOS" : $"{name} via FlowOS";
}

/// <summary>Resolves the name a notification sent in a teacher's name carries: the practitioner profile's display name, then the student profile's.</summary>
public interface IStudioLessSenderNameResolver
{
    Task<string?> ResolveAsync(PlatformActorId teacher, CancellationToken cancellationToken);
}

internal sealed class StudioLessSenderNameResolver(
    IPractitionerProfileRepository practitioners, IStudentProfileRepository students) : IStudioLessSenderNameResolver
{
    public async Task<string?> ResolveAsync(PlatformActorId teacher, CancellationToken cancellationToken)
    {
        var practitioner = await practitioners.FindByActorAsync(teacher, cancellationToken).ConfigureAwait(false);
        var student = await students.FindByActorAsync(teacher, cancellationToken).ConfigureAwait(false);

        return StudioLessSender.Choose(practitioner?.DisplayName, student?.DisplayName);
    }
}
