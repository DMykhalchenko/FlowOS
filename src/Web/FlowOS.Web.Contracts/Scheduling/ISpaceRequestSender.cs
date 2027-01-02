// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Scheduling;

/// <summary>Sends «Запит на заняття» from the page of a space (#7415, #14074): on the site in the process, in the app over the first-party API.</summary>
public interface ISpaceRequestSender
{
    /// <summary>False when there is no public page at that address; a refusal is an <see cref="InvalidOperationException"/> with the domain's code.</summary>
    Task<bool> SendAsync(string slug, PlatformActorId student, SpaceRequestDraft draft, CancellationToken cancellationToken);
}
