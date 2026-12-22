// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Security;
using System.Security.Claims;

namespace FlowOS.Web.Payments;

/// <summary>
/// «80% · 16 з 20 онлайн-оплат · Тариф» (D52-X66c, board <c>ActualProLimit80</c>): one payee of the person whose online payments this month are at 80 % of the limit or past it.
/// <paramref name="Used"/> may be above <paramref name="Limit"/> (a payer with no way to pay on site goes through past it, D52-X66b); <paramref name="Href"/> is the payee's «Тариф».
/// </summary>
public sealed record OnlinePaymentLimitReminder(PaymentsSubject Subject, int Used, int Limit, bool IsReached, string Href)
{
    /// <summary>The number in the ring: the share of the limit, never above 100.</summary>
    public int Percent => Limit <= 0 ? 100 : Math.Min(100, Used * 100 / Limit);
}

/// <summary>Reads the online-payment-limit rows of «Потребує дії» (D52-X66c). The row is read, never stored: it follows the month and Pro by itself.</summary>
public interface IOnlinePaymentLimitReminderClient
{
    /// <summary>The space's row (its host) and the teacher's own, each only from 80 % of its limit. Empty when the flag is off, the payee holds Pro, or nothing could be read.</summary>
    Task<IReadOnlyList<OnlinePaymentLimitReminder>> GetAsync(ClaimsPrincipal user, PlatformActorId actorId, CancellationToken cancellationToken);
}
