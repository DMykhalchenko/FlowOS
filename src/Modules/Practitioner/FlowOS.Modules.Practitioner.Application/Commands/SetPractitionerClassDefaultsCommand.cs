// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// #6957 / DEC-165 — the format and room link the teacher's create form opens with. Replaces both values;
// a blank link or a null format clears. The Pro gate runs first and only on a change INTO a gated value
// (an Online format or a link): clearing, InPerson and re-saving what is already stored stay open, so a
// lapsed teacher can still tidy the default (DEC-163 item 6).
public sealed record SetPractitionerClassDefaultsCommand(PlatformActorId ActorId, ClassFormat? Format, string? MeetingLink);

public sealed class SetPractitionerClassDefaultsHandler
{
    private readonly IPractitionerProfileRepository _repository;
    private readonly IProEntitlementQuery _pro;

    public SetPractitionerClassDefaultsHandler(IPractitionerProfileRepository repository, IProEntitlementQuery pro)
    {
        _repository = repository;
        _pro = pro;
    }

    public async Task HandleAsync(SetPractitionerClassDefaultsCommand command, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        var newLink = string.IsNullOrWhiteSpace(command.MeetingLink) ? null : command.MeetingLink.Trim();
        var intoGated = (command.Format is ClassFormat.Online or ClassFormat.Hybrid && profile.DefaultClassFormat is not (ClassFormat.Online or ClassFormat.Hybrid))
            || (newLink is not null && newLink != profile.DefaultMeetingLink);

        if (intoGated && !await _pro.IsProAsync(command.ActorId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);

        profile.SetDefaultClassFormat(command.Format);
        profile.SetDefaultMeetingLink(command.MeetingLink);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
