// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Student;

namespace FlowOS.Web.Settings;

/// <summary>«Безпека» for a screen with no server behind it (#13952): how the person signs in, and who sees their phone and e-mail. It has no way to change a sign-in: that is the web's.</summary>
public interface IMySecurityClient
{
    Task<MySecurity> GetAsync(PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>Answers with what is stored after the change.</summary>
    Task<ContactSharingDto> ShareAsync(PlatformActorId actor, TeacherContactDisclosureKind channel, ContactAudience audience, bool shared, CancellationToken cancellationToken);
}
