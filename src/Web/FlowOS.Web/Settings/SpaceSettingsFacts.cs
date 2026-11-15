// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

// The facts the short states on the right of the «Простір» settings rows are drawn from (D23-T2, boards SettingsPlaceSpace / DeskSettingsPlaceSpace, #7442). A fact that could not be read is null: the row then
// shows no state, because an unknown is not a claim — never a «0» or a «не підключено» the system did not measure.
public sealed record SpaceSettingsFacts(
    string? Slug = null,
    int? Disciplines = null,
    int? CancellationHours = null,
    int? MembershipPlans = null,
    int? Halls = null,
    int? Leaders = null,
    bool? ShopIsPro = null,
    bool? PaymentsConnected = null,
    bool? TelegramConnected = null,
    int? Administrators = null,
    SpaceTariffFact? Tariff = null);

public enum SpaceTariffKind
{
    Free,
    Trial,
    Pro,
}

public sealed record SpaceTariffFact(SpaceTariffKind Kind, DateTimeOffset? Until);
