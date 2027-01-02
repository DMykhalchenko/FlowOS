// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Public;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Scheduling;

// #7415 — the request goes to the TEACHER picked in «Кому»; the space is only the hint (D19-F3). «Що» and the format are not fields of the aggregate and travel in its note, in the language of the person who sends it.
internal sealed class SpaceRequestSender(
    IStudioPublicHomeClient spaces, PublicSpaceGate gate, IProposeSessionClient propose, ISessionInterestClient interest, IReleaseFlagGate released, StudioTime time,
    IStringLocalizer<PublicResource> localizer) : ISpaceRequestSender
{
    public async Task<bool> SendAsync(string slug, PlatformActorId student, SpaceRequestDraft draft, CancellationToken cancellationToken)
    {
        if (await gate.FindAsync(slug, student, cancellationToken) is not { } space
            || await spaces.GetAsync(slug, cancellationToken) is not { } home)
            return false;
        // Somebody who has left the space is answered like a teacher who cannot be asked.
        if (SessionRequestComposer.ActorOf(home, draft.Whom) is not { } actor)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestRequestUnavailable);

        var teacher = new PlatformActorId(actor);
        TenantId? hint = space;
        var format = localizer[$"SessionRequest.Format.{draft.Format}"].Value;
        // Days and part of day with no date (D52-X63l), and the words to the teacher join the note (D52-X63n); with the flag off «Коли» is a sentence and the window is the next day's morning.
        if (released.IsEnabled(ReleaseFlags.RelationshipsSeek))
            await propose.SendToTeacherAsync(student, teacher, new SeekWhen(draft.Days, draft.Parts, Time: null), SessionFormat.Individual, null, hint,
                SessionRequestComposer.Note(draft.What, format, draft.Words ?? string.Empty), cancellationToken);
        else
            await interest.RequestAsync(student, teacher, SessionRequestComposer.Window(time), SessionFormat.Individual,
                SessionRequestComposer.Note(draft.What, draft.When, format), hint, null, cancellationToken);

        return true;
    }
}
