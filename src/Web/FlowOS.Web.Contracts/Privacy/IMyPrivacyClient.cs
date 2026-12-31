// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Privacy;

/// <summary>«Приватність» for a screen with no server behind it (#13964). It cannot delete the account or hand over the file: those are the web's.</summary>
public interface IMyPrivacyClient
{
    Task<MyPrivacy> GetAsync(PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>Asks for a copy of the person's data and answers with the section after it. A refusal throws its code.</summary>
    Task<MyPrivacy> RequestCopyAsync(PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>Sends what is wrong to «Підтримка FlowOS» and files the request. A refusal throws its code.</summary>
    Task<MyPrivacyCorrection> CorrectAsync(PlatformActorId actor, string text, CancellationToken cancellationToken);
}
