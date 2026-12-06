// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Application.Ports;

/// <summary>
/// What Meta said about a failed send (#12200): enough to tell an expired Page token from a policy refusal from an
/// outage. <see cref="Message"/> is Meta's own text about the request, never the recipient's data.
/// </summary>
public sealed record MessengerProviderErrorDetail(
    int HttpStatus, int? Code, int? Subcode, string? Type, string? Message, string? FbtraceId)
{
    // Graph API error codes for an invalid or expired token (190) and a missing permission (200-299): a fault of the
    // Page's configuration that only someone with the Page can fix, so it is logged as an error, not a warning.
    private const int ErrorCodeInvalidToken = 190;
    private const int ErrorCodePermissionFirst = 200;
    private const int ErrorCodePermissionLast = 299;

    public bool IsConfigurationFault => Code is ErrorCodeInvalidToken or (>= ErrorCodePermissionFirst and <= ErrorCodePermissionLast);

    public override string ToString() =>
        $"http={HttpStatus} code={Code?.ToString() ?? "-"} subcode={Subcode?.ToString() ?? "-"} type={Type ?? "-"} fbtrace={FbtraceId ?? "-"} message={Message ?? "-"}";
}
