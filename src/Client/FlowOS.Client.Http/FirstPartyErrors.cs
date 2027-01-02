// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.ClientHttp;

// The server's error words and the domain code each one stands for, so the UI that already reads `InvalidOperationException(code)` from the server implementation reads the same thing here.
public static class FirstPartyErrors
{
    private static readonly Dictionary<string, string> Codes = new(StringComparer.Ordinal)
    {
        ["booking_not_open"] = DomainErrorCodes.Tenant.BookingNotOpen,
        ["class_started"] = DomainErrorCodes.Schedule.SlotAlreadyStarted,
        [DomainErrorCodes.Enrollment.NotActive] = DomainErrorCodes.Enrollment.NotActive,
        [DomainErrorCodes.Enrollment.StepNotInPath] = DomainErrorCodes.Enrollment.StepNotInPath,
        [DomainErrorCodes.Enrollment.PathNotPublished] = DomainErrorCodes.Enrollment.PathNotPublished,
        [DomainErrorCodes.Enrollment.AlreadyEnrolled] = DomainErrorCodes.Enrollment.AlreadyEnrolled,
        [DomainErrorCodes.Enrollment.CannotEnrolInOwnPlan] = DomainErrorCodes.Enrollment.CannotEnrolInOwnPlan,
        [DomainErrorCodes.Enrollment.NotYourPlan] = DomainErrorCodes.Enrollment.NotYourPlan,
        [DomainErrorCodes.Relationships.SeekWhenRequired] = DomainErrorCodes.Relationships.SeekWhenRequired,
        [DomainErrorCodes.Relationships.SeekWhenAmbiguous] = DomainErrorCodes.Relationships.SeekWhenAmbiguous,
        [DomainErrorCodes.Relationships.SeekCityUnknown] = DomainErrorCodes.Relationships.SeekCityUnknown,
        [DomainErrorCodes.Relationships.SeekDistrictNotInCity] = DomainErrorCodes.Relationships.SeekDistrictNotInCity,
        [DomainErrorCodes.Relationships.InterestDisciplineUnknown] = DomainErrorCodes.Relationships.InterestDisciplineUnknown,
        [DomainErrorCodes.Relationships.SeekRequestLimit] = DomainErrorCodes.Relationships.SeekRequestLimit,
        [DomainErrorCodes.Relationships.TooManyOpenRequests] = DomainErrorCodes.Relationships.TooManyOpenRequests,
        [DomainErrorCodes.Relationships.InterestRequestUnavailable] = DomainErrorCodes.Relationships.InterestRequestUnavailable,
        [DomainErrorCodes.Relationships.InterestRequestNotOpen] = DomainErrorCodes.Relationships.InterestRequestNotOpen,
        [DomainErrorCodes.Relationships.InterestRequestNotRenewable] = DomainErrorCodes.Relationships.InterestRequestNotRenewable,
        [DomainErrorCodes.Membership.PlanNotFound] = DomainErrorCodes.Membership.PlanNotFound,
        ["membership.plan_not_offered"] = "membership.plan_not_offered",
        ["membership.sale_to_self"] = "membership.sale_to_self",
        [DomainErrorCodes.Membership.PlanNotAvailable] = DomainErrorCodes.Membership.PlanNotAvailable,
        [DomainErrorCodes.Membership.PlanNotGiftable] = DomainErrorCodes.Membership.PlanNotGiftable,
        [DomainErrorCodes.Gift.RecipientNameInvalid] = DomainErrorCodes.Gift.RecipientNameInvalid,
        [DomainErrorCodes.Gift.WishTooLong] = DomainErrorCodes.Gift.WishTooLong,
        [DomainErrorCodes.Payment.LiqPayPublicKeyMissing] = DomainErrorCodes.Payment.LiqPayPublicKeyMissing,
        [DomainErrorCodes.Payment.LiqPayDemoCredential] = DomainErrorCodes.Payment.LiqPayDemoCredential,
        ["payment.provider_not_connected"] = "payment.provider_not_connected",
    };

    public static async Task<Exception> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var error = await ReadErrorWordAsync(response, cancellationToken).ConfigureAwait(false);
        return Codes.TryGetValue(error, out var code)
            ? new InvalidOperationException(code)
            : new FirstPartyApiException(response.StatusCode == 0 ? HttpStatusCode.InternalServerError : response.StatusCode, error);
    }

    private static async Task<string> ReadErrorWordAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out var word) && word.ValueKind == JsonValueKind.String
                ? word.GetString() ?? "unknown"
                : "unknown";
        }
        catch (JsonException)
        {
            return "unknown";
        }
    }
}
