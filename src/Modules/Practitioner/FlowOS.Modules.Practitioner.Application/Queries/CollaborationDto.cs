using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record CollaborationDto(
    Guid Id,
    Guid TenantId,
    Guid PractitionerActorId,
    Guid ProfileId,
    string Status,
    bool PorukaGranted,
    string? TenantName = null)
{
    public static CollaborationDto From(StudioCollaboration collaboration) =>
        new(collaboration.Id.Value,
            collaboration.TenantId.Value,
            collaboration.PractitionerActorId.Value,
            collaboration.ProfileId.Value,
            collaboration.Status.ToString(),
            collaboration.PorukaGranted);
}
