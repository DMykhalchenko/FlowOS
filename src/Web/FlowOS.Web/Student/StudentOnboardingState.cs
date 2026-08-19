// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Student;

// Scoped per Blazor circuit: caches IsOnboardingComplete so the gate layout
// doesn't hit the DB on every navigation within a session.
internal sealed class StudentOnboardingState
{
    private bool? _isComplete;

    public async ValueTask<bool> GetIsCompleteAsync(
        PlatformActorId actorId, IStudentClient client, CancellationToken cancellationToken)
    {
        if (_isComplete.HasValue) return _isComplete.Value;
        var profile = await client.GetOwnProfileAsync(actorId, cancellationToken).ConfigureAwait(false);
        _isComplete = profile?.IsOnboardingComplete ?? false;
        return _isComplete.Value;
    }

    public void MarkComplete() => _isComplete = true;
}
