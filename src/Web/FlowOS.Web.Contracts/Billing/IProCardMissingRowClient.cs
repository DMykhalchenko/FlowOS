// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Components;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace FlowOS.Web.Billing;

/// <summary>«Картки для Pro немає · додати до 14 січня · Тариф» (#12093, board <c>ActualProNoCard</c>).</summary>
public sealed record ProCardMissingRow(DateTimeOffset EndsAt, string Href);

/// <summary>Reads the card-missing row of «Потребує дії». The row is read, never stored: it goes by itself when a card is added or Pro ends.</summary>
public interface IProCardMissingRowClient
{
    /// <summary>The row of the person's space, for its owner and administrators; null when there is nothing to say or it could not be read.</summary>
    Task<ProCardMissingRow?> GetAsync(ClaimsPrincipal user, CancellationToken cancellationToken);
}
