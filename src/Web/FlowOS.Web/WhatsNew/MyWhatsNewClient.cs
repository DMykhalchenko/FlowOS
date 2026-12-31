// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Shell;

namespace FlowOS.Web.WhatsNew;

// #13970 — what the web's page reads itself, read for the app.
internal sealed class MyWhatsNewClient(IChangelogSource changelog, IWhatsNewViewClient views, IPersonPrincipalReader principals) : IMyWhatsNewClient
{
    public async Task<MyWhatsNew> GetAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var read = changelog.Load();
        var person = await principals.ReadAsync(actor);
        var viewed = await views.LastViewedAsync(actor.Value, cancellationToken);
        return new MyWhatsNew(read.Releases, read.FailedWindows, person is null ? [] : ChangelogAudiences.Of(person), ChangelogAudiences.DayOf(viewed));
    }

    public Task MarkViewedAsync(PlatformActorId actor, CancellationToken cancellationToken) => views.MarkViewedAsync(actor.Value, cancellationToken);
}
