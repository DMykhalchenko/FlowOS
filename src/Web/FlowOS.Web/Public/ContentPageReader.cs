// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Public;

// The written page for a request of the app, over the clients the site's two pages read. The site's middleware answers for a space nobody is owed; here the gate does.
public sealed class ContentPageReader(
    IPractitionerClient practitioners, IPublicPlatformContentClient ofTeachers, IPublicContentClient ofSpaces, PublicSpaceGate gate) : IContentPageReader
{
    public async Task<WrittenPage?> ReadAsync(ContentPageAddress address, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        if (address.OfTeacher)
            return await practitioners.GetPublicProfileBySlugAsync(address.Author, cancellationToken) is { } teacher
                && await ofTeachers.GetPublishedPageAsync(new PlatformActorId(teacher.ActorId), address.Page, cancellationToken) is { } own
                    ? new WrittenPage(own, teacher.DisplayName)
                    : null;

        return await gate.FindAsync(address.Author, viewer, cancellationToken) is not null
            && await ofSpaces.GetPublishedPageBySlugAsync(address.Author, address.Page, cancellationToken) is { } page
                ? new WrittenPage(page, page.TenantName ?? address.Author)
                : null;
    }
}
