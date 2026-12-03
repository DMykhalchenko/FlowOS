// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Student;

namespace FlowOS.Web.Profile;

/// <summary>Reads a student's profile checklist (D52-P11): what «Меню» counts on the role card and the sheet lists.</summary>
public interface IStudentProfileChecklistClient
{
    /// <summary>Null when it could not be read: the caller then draws no counter, never «0 з 5».</summary>
    Task<StudentProfileChecklist?> GetAsync(ClaimsPrincipal user, PlatformActorId actorId, CancellationToken cancellationToken);
}

// Each client below resolves its own store per operation (ADR-0014), and the reads run one after another, so nothing here shares the circuit's DbContext
// with a sibling component's load (#2453).
public sealed class StudentProfileChecklistClient(
    IPersonAvatarClient avatars,
    IStudentClient students,
    FlowOS.Web.Practitioner.IPractitionerClient practitioners,
    IAccountContactClient contacts,
    IFollowClient follows,
    ILogger<StudentProfileChecklistClient> logger) : IStudentProfileChecklistClient
{
    public async Task<StudentProfileChecklist?> GetAsync(ClaimsPrincipal user, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        try
        {
            var avatar = await avatars.GetAsync(actorId, cancellationToken).ConfigureAwait(false);
            var profile = await students.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
            var practitioner = await practitioners.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
            var contact = await contacts.GetOwnAsync(user, cancellationToken).ConfigureAwait(false);
            var followsAnyone = await follows.FollowsAnyoneAsync(actorId, cancellationToken).ConfigureAwait(false);
            return StudentProfileChecklist.For(new StudentProfileFacts(
                HasPhoto: !string.IsNullOrWhiteSpace(avatar),
                // #12019 — the name the «Профіль» category shows and edits (PersonalInfoSettingsBody): the teacher's first, then the student's. A teacher's
                // student profile may hold another name (the demo teacher: «Демо Викладач» on screen), and the item must not ask for a name already there.
                DisplayName: practitioner?.DisplayName ?? profile?.DisplayName,
                Phone: contact.Phone,
                Email: contact.Email,
                Interests: profile?.DisciplinePreferences.Count ?? 0,
                FollowsAnyone: followsAnyone));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Student profile checklist could not be read for actor {ActorId}", actorId.Value);
            return null;
        }
    }
}
