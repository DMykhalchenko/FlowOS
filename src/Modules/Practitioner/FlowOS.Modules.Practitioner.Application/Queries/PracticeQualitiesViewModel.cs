// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Application.Queries;

// DEC-037 — saturation/glow are self-or-participant-only; never included in public API responses.
// Build() is the only factory — visibility decision happens here, not in the caller.
public sealed record PracticeQualitiesViewModel(bool IsVisible, IReadOnlyList<DisciplineQualityDto> Disciplines)
{
    public static PracticeQualitiesViewModel Build(PracticeQualitiesDto? data, bool isOwnerOrParticipant) =>
        isOwnerOrParticipant && data is not null
            ? new(true, data.Disciplines)
            : new(false, []);
}
