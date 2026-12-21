// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// One rental of a studio's hall the teacher has the use of (a live HostLease for a named hall), as step 3 «Де» lists it for «особисто» (board EventWherePersonal, D21-O4).
// The wizard runs no query of its own: the page reads the leases once and hands these down. Coverage is the whole class inside the rental's window — the same question
// the place-in-leased-hall command asks again, authoritatively, when the class is saved.
public sealed record WizardRental(Guid StudioTenantId, Guid HallId, string HallName, string StudioName, DateTimeOffset FromUtc, DateTimeOffset ToUtc)
{
    public bool Covers(DateTimeOffset startUtc, DateTimeOffset endUtc) => FromUtc <= startUtc && endUtc <= ToUtc;

    public string Key => $"{StudioTenantId:N}:{HallId:N}";
}
