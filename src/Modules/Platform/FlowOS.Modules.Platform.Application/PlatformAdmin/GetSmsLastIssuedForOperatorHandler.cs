// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

public sealed record GetSmsLastIssuedForOperatorQuery(OperatorContext Operator);

/// <summary>
/// The SMS provider's «last event» on the operator's table of providers (DEC-321, #7585): when the newest code was issued. A send that the
/// provider refused is only logged, never recorded, so the table has no failure count for SMS — it says «невідомо», not zero.
/// </summary>
public sealed class GetSmsLastIssuedForOperatorHandler
{
    private readonly IPlatformAdminSmsRepository _sms;

    public GetSmsLastIssuedForOperatorHandler(IPlatformAdminSmsRepository sms) => _sms = sms;

    public Task<DateTimeOffset?> HandleAsync(GetSmsLastIssuedForOperatorQuery query, CancellationToken cancellationToken)
        => _sms.LastIssuedAtAsync(cancellationToken);
}
