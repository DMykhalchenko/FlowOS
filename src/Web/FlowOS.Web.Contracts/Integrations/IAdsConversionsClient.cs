// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;

namespace FlowOS.Web.Integrations;

/// <summary>Whose connection the sheet «Конверсії реклами» opens: a space's when <paramref name="Space"/> is set, else the person's own as a teacher.</summary>
/// <param name="Actor">The signed-in person. For a space their right to act for it is checked again on every call.</param>
public readonly record struct AdsConversionsOwner(PlatformActorId Actor, TenantId? Space = null);

public interface IAdsConversionsClient
{
    bool IsEnabled { get; }

    /// <summary>Null when there is nothing to show: the flag is off, or the person may not act for the space.</summary>
    Task<AdsConversionsView?> GetAsync(AdsConversionsOwner owner, CancellationToken cancellationToken);

    /// <summary>Connects or replaces. A refusal is a domain error with a text for the person.</summary>
    Task ConnectAsync(AdsConversionsOwner owner, string? datasetId, string? accessToken, CancellationToken cancellationToken);

    Task DisconnectAsync(AdsConversionsOwner owner, CancellationToken cancellationToken);
}
