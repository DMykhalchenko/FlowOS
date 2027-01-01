// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Integrations;

namespace FlowOS.Tests.Component;

// No browser holds a permission unless a test sets Rows.
internal sealed class FakeAdPermissionsClient : IAdPermissionsClient
{
    public List<AdPermissionRow> Rows { get; } = [];
    public List<Guid> Listed { get; } = [];
    public List<(Guid VisitorKey, string RecipientKey)> Withdrawn { get; } = [];
    public List<Guid> WithdrawnAll { get; } = [];
    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<AdPermissionRow>> ListAsync(Guid visitorKey, CancellationToken cancellationToken)
    {
        Listed.Add(visitorKey);
        return Task.FromResult<IReadOnlyList<AdPermissionRow>>(Rows);
    }

    public Task WithdrawAsync(Guid visitorKey, string recipientKey, CancellationToken cancellationToken)
    {
        if (Failure is not null)
            throw Failure;

        Withdrawn.Add((visitorKey, recipientKey));
        return Task.CompletedTask;
    }

    public Task WithdrawAllAsync(Guid visitorKey, CancellationToken cancellationToken)
    {
        if (Failure is not null)
            throw Failure;

        WithdrawnAll.Add(visitorKey);
        return Task.CompletedTask;
    }
}
