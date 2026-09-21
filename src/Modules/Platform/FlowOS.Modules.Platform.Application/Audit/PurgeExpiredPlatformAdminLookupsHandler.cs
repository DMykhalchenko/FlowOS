// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Audit;

public sealed class PurgeExpiredPlatformAdminLookupsHandler
{
    private readonly IPlatformAdminLookupAuditRepository _repository;

    public PurgeExpiredPlatformAdminLookupsHandler(IPlatformAdminLookupAuditRepository repository) => _repository = repository;

    public Task<int> HandleAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => _repository.DeleteOlderThanAsync(now - PlatformAdminLookupRetention.Period, cancellationToken);
}
