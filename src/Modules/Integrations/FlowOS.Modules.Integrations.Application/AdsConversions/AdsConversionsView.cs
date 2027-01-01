// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.AdsConversions;

namespace FlowOS.Modules.Integrations.Application.AdsConversions;

/// <summary>What Settings shows of a connection. Never carries the token.</summary>
public sealed record AdsConversionsView(bool IsConnected, string? DatasetId, DateTimeOffset? TermsAcceptedAt, DateTimeOffset? LastEventAt = null)
{
    public static readonly AdsConversionsView NotConnected = new(false, null, null);

    internal static AdsConversionsView Of(AdsConversionConnection? connection) =>
        connection is { IsConnected: true }
            ? new AdsConversionsView(true, connection.DatasetId, connection.TermsAcceptedAt, connection.LastEventAt)
            : NotConnected;
}
