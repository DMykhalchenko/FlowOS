// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// The name a person goes by across FlowOS, for the operator's studio card (#7555, D34-S2). An account carries no name (DEC-126 — the key is the phone); a name is the
/// person's PROFILE's, which Platform may not read — so this is the narrow contract the composition root fills: the student profile first, the practitioner profile as
/// the fallback, the order every other place uses. Null when the person has neither. One person, one name, and nothing else leaves through it.
/// </summary>
public interface IStudioOwnerNameReader
{
    Task<string?> ReadAsync(PlatformActorId person, CancellationToken cancellationToken);
}
