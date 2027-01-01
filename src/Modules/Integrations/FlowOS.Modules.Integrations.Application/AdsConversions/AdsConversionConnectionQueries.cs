// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.AdsConversions;

public static class AdsConversionConnectionQueries
{
    /// <summary>Whether this owner's connection is switched on: without it nobody is asked and nothing is kept or sent.</summary>
    public static async Task<bool> IsOnAsync(
        this IAdsConversionConnectionRepository connections, AdsRecipient recipient, CancellationToken cancellationToken) => recipient switch
        {
            AdsRecipient.Space space => (await connections.FindForSpaceAsync(space.TenantId, cancellationToken).ConfigureAwait(false))?.IsConnected == true,
            AdsRecipient.Teacher teacher => (await connections.FindForTeacherAsync(teacher.ActorId, cancellationToken).ConfigureAwait(false))?.IsConnected == true,
            _ => false,
        };
}
