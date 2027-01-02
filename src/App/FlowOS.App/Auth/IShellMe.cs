// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.Auth;

// Who the tokens belong to: GET /api/me through the pipeline that carries them (ADR-0032).
public interface IShellMe
{
    Task<ShellMe> ReadAsync(CancellationToken cancellationToken);
}

public sealed record ShellMe(Guid ActorId, Guid DeviceId, bool SavedSchedule = false);
