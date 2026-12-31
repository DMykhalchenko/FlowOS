// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Account;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Student;

public sealed class MyDisciplinesClient(IStudentClient students, ICatalogueReader catalogue, IAccountIdentityReader identities, IStringLocalizer<SharedResource> shared) : IMyDisciplinesClient
{
    public async Task<MyDisciplinesDto> ReadAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        var profile = await students.GetOwnProfileAsync(person, cancellationToken);
        return new MyDisciplinesDto(profile?.DisciplinePreferences ?? [], catalogue.GetGroups(CatalogueKind.Discipline), catalogue.GetAll(CatalogueKind.Discipline));
    }

    // The name is used only when the person has no student profile yet (#3229).
    public async Task SaveAsync(PlatformActorId person, IReadOnlyList<string> chosen, CancellationToken cancellationToken)
    {
        var identity = await identities.ReadAsync(person, cancellationToken);
        await students.SetDisciplinePreferencesAsync(person, identity?.DisplayName ?? shared["Facet.Student"].Value, chosen, cancellationToken);
    }
}
