// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Adapters;

// #14054 — an abonement that cannot be drawn is an answer, not a fault, and an Error line raises a production incident.
internal static class VisitDrawRefusal
{
    private static readonly HashSet<string> Expected = new(StringComparer.Ordinal)
    {
        DomainErrorCodes.Membership.VisitsExhausted,
        DomainErrorCodes.Membership.Expired,
        DomainErrorCodes.Membership.NotYetValid,
        DomainErrorCodes.Membership.Frozen,
        DomainErrorCodes.Membership.NotAMember,
    };

    public static LogLevel LevelOf(Exception ex)
        => ex is InvalidOperationException && Expected.Contains(ex.Message) ? LogLevel.Warning : LogLevel.Error;
}
