// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Platform.Application.PlatformAdmin;

namespace FlowOS.Web.Conversations;

// The operator's profile name (the one person-name read every place shares: the student profile's, then the practitioner profile's), cut to its first word —
// «Данило Михальченко» is shown as «Данило» (DEC-425). A name with no word in it is no name.
public sealed class SupportOperatorNameReader : ISupportOperatorNameReader
{
    private readonly IStudioOwnerNameReader _names;

    public SupportOperatorNameReader(IStudioOwnerNameReader names) => _names = names;

    public async Task<string?> ReadFirstNameAsync(PlatformActorId @operator, CancellationToken cancellationToken)
    {
        var full = await _names.ReadAsync(@operator, cancellationToken).ConfigureAwait(false);
        var first = full?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return string.IsNullOrEmpty(first) ? null : first;
    }
}
