// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #11392 (owner 2026-11-24, report of #11389) — a demo scenario's teacher («Демо Викладач») is a STUDIO's instructor linked to the host's account, and the class sheet draws the «›» that leads to the teacher's
// page only when that profile is public (#4801: no link to a page that would answer 404). The scenarios created the profile and never activated it, so the sheet of their classes had no «›». Activation refuses
// anything but a Draft and a profile with no discipline, so this reads the state rather than "did we just create it", and adds the scenario's own discipline only when there is none. It runs on EVERY seed, not
// in the create-once half: a stand that already exists gets it at its next run (the same reason as the other top-ups of these scenarios).
internal static class DemoTeacherProfile
{
    internal static async Task EnsureActiveAsync(
        IServiceProvider services, PlatformActorId actorId, string discipline, string category, CancellationToken cancellationToken)
    {
        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();
        if (await profiles.FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false) is not { Status: PractitionerStatus.Draft } profile)
            return;

        if (profile.Disciplines.Count == 0)
        {
            await services.GetRequiredService<AddDisciplineHandler>()
                .HandleAsync(new AddDisciplineCommand(profile.Id, discipline, category), cancellationToken)
                .ConfigureAwait(false);
        }

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(profile.Id), cancellationToken)
            .ConfigureAwait(false);
    }
}
