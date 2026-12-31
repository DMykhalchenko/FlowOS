// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Relationships;

// «Мої запити» (MySeekRequests, MySeekRequestSheet; D52-X63, X63a; #12147): the student's own «Шукаю» requests, «Подовжити на 30 днів»
// and «Скасувати запит». Every call reads and writes as the given student only; the handlers refuse anyone else's request.
public interface IMySeekRequestsClient
{
    Task<IReadOnlyList<MySeekRequestRow>> GetAsync(PlatformActorId student, CancellationToken cancellationToken);

    Task RenewAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken);

    Task WithdrawAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken);
}
