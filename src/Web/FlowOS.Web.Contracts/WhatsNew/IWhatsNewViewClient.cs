// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Web.WhatsNew;

public interface IWhatsNewViewClient
{
    // How many changelog entries came out since this person last opened «Що нового». The first read for an account with no baseline takes
    // it (there is no registration date to count from) and answers zero, so nobody is told the whole history is new.
    Task<int> CountNewAsync(Guid userId, CancellationToken cancellationToken);

    Task MarkViewedAsync(Guid userId, CancellationToken cancellationToken);

    // When this person last opened «Що нового», or null when they never have; the page reads it before it marks the visit, to dot the releases that are new.
    Task<DateTimeOffset?> LastViewedAsync(Guid userId, CancellationToken cancellationToken);
}
