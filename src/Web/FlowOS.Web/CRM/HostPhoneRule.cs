// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.CRM;

// ONE rule for «may the person who runs this place see this student's phone, and which number is it» — the client card's «Подзвонити» and the roster's namesake tail (D52-X59a: «хвіст іде за
// тим самим правилом, що й повний номер») both ask it, so they cannot disagree. It answers the number or null and audits nothing: the callers show a permission or a mask, never the contact
// (DEC-153 item 3 audits a read that RETURNS a contact). Every service is resolved from the caller's scope, and only when the branch needs it.
internal static class HostPhoneRule
{
    // The viewer's place decides the rule: the space's owner or administrator reads the space's rule, anyone else the teacher's. A client with no account is the space's own record (DEC-032):
    // its number is the space's, so its host sees it and a teacher who only leads the class does not.
    public static async Task<string?> ForViewerAsync(
        IServiceProvider sp, IReleaseFlagGate release, TenantId tenantId, ClientDto client, PlatformActorId viewer, CancellationToken ct)
    {
        var host = await sp.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(viewer, tenantId, ct).ConfigureAwait(false);
        return await ForViewerAsync(sp, release, client, viewer, host, ct).ConfigureAwait(false);
    }

    // The same rule for a caller that asked «is the viewer the space's owner or administrator» once for a whole list (#12097: «Хто записався»), rather than once per row.
    public static async Task<string?> ForViewerAsync(
        IServiceProvider sp, IReleaseFlagGate release, ClientDto client, PlatformActorId viewer, bool host, CancellationToken ct)
    {
        if (client.LinkedActorId is not { } linked)
            return host ? Present(client.Phone) : null;

        return host
            ? await SpaceAsync(sp, release, client, new PlatformActorId(linked), ct).ConfigureAwait(false)
            : await TeacherAsync(sp, viewer, new PlatformActorId(linked), ct).ConfigureAwait(false);
    }

    // DEC-032: the space whose client this is sees the phone from ITS OWN record, whatever the student shared with teachers — DEC-391 changed the rule for teachers only (#11044: the edge a space
    // owner never has hid 18 of 21 phones on prod). D52-V1 (flag on): a space reads what the student shares with spaces — the account's phone, or the record's copy of it — and ALWAYS the number
    // the space typed itself, which is its own data. So switching the share off takes away the account's number, never the space's own. Flag off: the record's phone, as #11044 left it. The
    // caller has already proved the viewer the space's owner or administrator and the client its linked client, so nothing here widens beyond the person's own consent.
    public static async Task<string?> SpaceAsync(IServiceProvider sp, IReleaseFlagGate release, ClientDto client, PlatformActorId student, CancellationToken ct)
    {
        var record = Present(client.Phone);
        if (!release.IsEnabled(ReleaseFlags.AccountSpaceContactSharing))
            return record;

        if (record is not null && !client.PhoneFromAccount)
            return record;

        var permission = await sp.GetRequiredService<GetStudentContactForSpaceHandler>()
            .HandleAsync(new GetStudentContactForSpaceQuery(student), ct).ConfigureAwait(false);
        if (!permission.Phone)
            return null;

        return record ?? await AccountPhoneAsync(sp, student).ConfigureAwait(false);
    }

    // The student shares the phone, the viewer holds an OPEN edge to them (and this edge's override leaves it on), and the account HAS a phone — the same three conditions the student's own
    // «Мої викладачі» sheet uses. A viewer with no edge to the person gets nothing: never a wider answer than the student gave.
    public static async Task<string?> TeacherAsync(IServiceProvider sp, PlatformActorId viewer, PlatformActorId student, CancellationToken ct)
    {
        var permission = await sp.GetRequiredService<GetStudentContactForTeacherHandler>()
            .HandleAsync(new GetStudentContactForTeacherQuery(viewer, student), ct).ConfigureAwait(false);
        return permission.Phone ? await AccountPhoneAsync(sp, student).ConfigureAwait(false) : null;
    }

    private static async Task<string?> AccountPhoneAsync(IServiceProvider sp, PlatformActorId student)
    {
        var account = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(student.Value.ToString()).ConfigureAwait(false);
        return Present(account?.PhoneNumber);
    }

    private static string? Present(string? phone) => string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
}
