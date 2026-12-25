// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Application.Misconduct;

public interface IAppMisconductRepository
{
    Task<AppMisconductReport?> FindReportAsync(AppMisconductReportId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<AppMisconductReport>> GetReportsOfAppsAsync(IReadOnlyCollection<AppRegistrationId> appIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<AppMisconductResponse>> GetResponsesAsync(IReadOnlyCollection<AppMisconductReportId> reportIds, CancellationToken cancellationToken);
    Task<AppMisconductReport?> FindStudioReportAsync(Guid studioId, AppRegistrationId appId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AppMisconductReport>> GetReportsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<AppMisconductReviewOutcome>> GetOutcomesAsync(IReadOnlyCollection<AppRegistrationId> appIds, CancellationToken cancellationToken);

    void Add(AppMisconductReport report);
    void Add(AppMisconductReviewOutcome outcome);

    void Add(AppMisconductResponse response);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
