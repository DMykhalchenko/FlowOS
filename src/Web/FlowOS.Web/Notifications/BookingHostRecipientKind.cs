// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications;

/// <summary>
/// Which of <see cref="BookingHostRecipientResolver"/>'s two branches produced the recipient (#4139).
/// </summary>
/// <remarks>
/// The two are not two people on two paths — they are scoped by DIFFERENT MODELS, which is why the branch
/// has to travel with the notification instead of being re-derived later from the template key:
/// <list type="bullet">
/// <item><description><see cref="LinkedInstructor"/> — ACTOR-scoped and crosses tenants. A collaborating
/// practitioner has their own tenant, so nothing tenant-scoped can show them the studio slot they were
/// told about.</description></item>
/// <item><description><see cref="TenantHost"/> — the notification's own tenant IS the recipient's, so a
/// tenant-scoped studio surface shows exactly the booking the message is about.</description></item>
/// </list>
/// Not persisted anywhere — the ROUTE it decides is what the notification carries.
/// </remarks>
public enum BookingHostRecipientKind
{
    LinkedInstructor,
    TenantHost,
}
